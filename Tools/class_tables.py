"""reads the entity class layouts out of a running 64 bit gmod dedicated server

usage: python class_tables.py <server process id>
writes Code/Protocol/ClassTables.cs, needed again whenever gmod updates
"""
import ctypes
import re
import struct
import sys
import zlib
from ctypes import wintypes
from pathlib import Path

OUTPUT = Path(__file__).resolve().parent.parent / "Code/Protocol/ClassTables.cs"
PROCESS_ACCESS = 0x0410
LIST_ALL_MODULES = 3
MAX_CLASSES = 2048
MAX_PROPS = 4096
PROP_SIZE = 128
FLAG_EXCLUDE = 1 << 6
TYPE_ARRAY = 5
TYPE_DATA_TABLE = 6
NAME = re.compile(rb"[A-Za-z_]\w{2,80}\0")

kernel = ctypes.WinDLL("kernel32", use_last_error=True)
psapi = ctypes.WinDLL("psapi", use_last_error=True)
kernel.OpenProcess.restype = wintypes.HANDLE
kernel.ReadProcessMemory.argtypes = [wintypes.HANDLE, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p]
psapi.EnumProcessModulesEx.argtypes = [wintypes.HANDLE, ctypes.c_void_p, wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD]
psapi.GetModuleBaseNameW.argtypes = [wintypes.HANDLE, ctypes.c_void_p, wintypes.LPWSTR, wintypes.DWORD]
psapi.GetModuleInformation.argtypes = [wintypes.HANDLE, ctypes.c_void_p, ctypes.c_void_p, wintypes.DWORD]


class ModuleInfo(ctypes.Structure):
	_fields_ = [("base", ctypes.c_void_p), ("size", wintypes.DWORD), ("entry", ctypes.c_void_p)]


class Process:
	def __init__(self, process_id):
		self.handle = kernel.OpenProcess(PROCESS_ACCESS, False, process_id)
		if not self.handle:
			sys.exit(f"cannot open process {process_id}")

	# returns bytes from the process, or nothing if the address is not readable
	def read(self, address, size):
		buffer = ctypes.create_string_buffer(size)
		if not kernel.ReadProcessMemory(self.handle, address, buffer, size, None):
			return None
		return buffer.raw

	# returns the zero terminated text at an address
	def text(self, address):
		data = b""
		while address and b"\0" not in data and len(data) < 512:
			part = self.read(address + len(data), 32)
			if part is None:
				return None
			data += part
		return data.split(b"\0")[0].decode("ascii", "replace")

	# returns the base address and contents of a loaded module
	def module(self, name):
		modules = (ctypes.c_void_p * 1024)()
		needed = wintypes.DWORD()
		psapi.EnumProcessModulesEx(self.handle, modules, ctypes.sizeof(modules), ctypes.byref(needed), LIST_ALL_MODULES)
		for module in modules[:needed.value // 8]:
			found = ctypes.create_unicode_buffer(260)
			psapi.GetModuleBaseNameW(self.handle, module, found, 260)
			if found.value.lower() == name:
				info = ModuleInfo()
				psapi.GetModuleInformation(self.handle, module, ctypes.byref(info), ctypes.sizeof(info))
				pages = [self.read(module + at, 4096) or bytes(4096) for at in range(0, info.size, 4096)]
				return module, b"".join(pages)
		sys.exit(f"{name} is not loaded")


# returns the class list, whose nodes hold name, table, next, id
def read_classes(process):
	base, image = process.module("server.dll")
	previous = {}
	nodes = {}
	for at in range(0, len(image) - 32, 8):
		name, table, following, class_id = struct.unpack_from("<QQQi", image, at)
		inside = base <= name < base + len(image) and base <= table < base + len(image)
		if inside and 0 <= class_id < MAX_CLASSES and NAME.match(image, name - base):
			nodes[base + at] = (name, table, following, class_id)
	for address, (_, _, following, _) in nodes.items():
		if following in nodes:
			previous[following] = address
	chains = []
	for address in nodes:
		if address in previous:
			continue
		chain = []
		while address in nodes and len(chain) < MAX_CLASSES:
			chain.append(address)
			address = nodes[address][2]
		chains.append(chain)
	longest = max(chains, key=len)
	return [(process.text(nodes[a][0]), nodes[a][1], nodes[a][3]) for a in longest]


# returns a table and its properties, reading each table once
def read_table(process, address, tables):
	if address in tables:
		return tables[address]
	props, count, name = struct.unpack("<QixxxxQ", process.read(address, 24))
	if not 0 <= count <= MAX_PROPS:
		sys.exit(f"table at {address:x} has {count} properties, the layout must have changed")
	table = {"name": process.text(name), "props": []}
	tables[address] = table
	data = process.read(props, count * PROP_SIZE) if count else b""
	for at in range(0, len(data), PROP_SIZE):
		kind, bits, low, high = struct.unpack_from("<iiff", data, at + 16)
		elements, exclude, _, var_name = struct.unpack_from("<ixxxxQQQ", data, at + 48)
		flags = struct.unpack_from("<i", data, at + 84)[0]
		child = struct.unpack_from("<Q", data, at + 104)[0]
		table["props"].append({
			"name": process.text(var_name),
			"type": kind,
			"bits": bits,
			"low": low,
			"high": high,
			"elements": elements,
			"flags": flags,
			"exclude": process.text(exclude) if flags & FLAG_EXCLUDE else None,
			"table": read_table(process, child, tables)["name"] if kind == TYPE_DATA_TABLE and child else None,
		})
	return table


# returns the checksum of a table continued from an earlier one
def hash_table(table, crc):
	parts = [table["name"].encode(), struct.pack("<i", len(table["props"]))]
	for prop in table["props"]:
		parts += [struct.pack("<i", prop["type"]), prop["name"].encode(), struct.pack("<i", prop["flags"])]
		if prop["type"] == TYPE_DATA_TABLE:
			parts.append(prop["table"].encode())
		elif prop["flags"] & FLAG_EXCLUDE:
			parts.append(prop["exclude"].encode())
		elif prop["type"] == TYPE_ARRAY:
			parts.append(struct.pack("<i", prop["elements"]))
		else:
			parts.append(struct.pack("<ffi", prop["low"], prop["high"], prop["bits"]))
	return zlib.crc32(b"".join(parts), crc)


# returns the layouts as the text that ClassLayout.Parse reads
def format_layouts(classes, tables):
	lines = [f"class\t{class_id}\t{name}\t{table['name']}" for name, table, class_id in sorted(classes, key=lambda c: c[2])]
	for table in tables:
		lines.append(f"table\t{table['name']}")
		for prop in table["props"]:
			numbers = [prop["type"], prop["bits"], f"{prop['low']:.9g}", f"{prop['high']:.9g}", prop["elements"], prop["flags"]]
			lines.append("\t".join([prop["name"].replace('"', ""), *map(str, numbers), prop["exclude"] or prop["table"] or ""]))
	return "\n".join(lines)


def main():
	process = Process(int(sys.argv[1]))
	tables = {}
	classes = [(name, read_table(process, address, tables), class_id) for name, address, class_id in read_classes(process)]
	crc = 0
	for _, table, _ in classes:
		crc = hash_table(table, crc)
	_, engine = process.module("engine.dll")
	if struct.pack("<I", crc) not in engine:
		sys.exit("the engine holds a different hash, the layout must have changed")
	signed = struct.unpack("<i", struct.pack("<I", crc))[0]
	code = f'''// generated by Tools/class_tables.py, do not edit
public static class ClassTables
{{
	// hash of the layouts, which servers compare with their own
	public const int HASH = {signed};

	// every networked class and the properties in its tables
	public const string TEXT = """
{format_layouts(classes, tables.values())}
""";
}}
'''
	OUTPUT.write_text(code, newline="\r\n")
	print(f"{len(classes)} classes, {len(tables)} tables, hash {signed}")


main()
