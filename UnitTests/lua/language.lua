-- run by LuaLanguageTests and on a real server with lua_openscript, which wrote the expected output to its data folder
local out = {}
local function p(...) local t = {} for i = 1, select("#", ...) do t[i] = tostring((select(i, ...))) end out[#out+1] = table.concat(t, " ") end
local function e(f, ...) local r = {pcall(f, ...)} p("pcall", r[1], (tostring(r[2]):gsub("to '[^']*'", "to it"):gsub("0x%x+", "somewhere"))) end
local function section(n) out[#out+1] = "== " .. n end
section "numbers"
p(1, 1.5, -0, 0/0 ~= 0/0, 1/0, -1/0, 1e15, 1e14, 123456789012345, 1e100, 0.1, 1/3, 100, 2^53, 1e-5, 1.0)
p(5 % 3, -5 % 3, 5 % -3, 5.5 % 2, 2^10, 2^0.5, 7 / 2, -2^2, 5 % math.huge, -5 % math.huge)
p(0x10, 0xff, 0x1p4, 1e2, .5, 3., 0xA.8p0, "10" + 5, "0x10" + 0, 10 .. 20)
p(tonumber("  12  "), tonumber("12a"), tonumber(""), tonumber("1e2"), tonumber("0x1F"), tonumber("ff", 16), tonumber("777", 8), tonumber("zz", 36), tonumber("9", 8), tonumber("-10", 2), tonumber("inf"), tonumber("nan") ~= nil, tonumber(" "), tonumber("0b101"), tonumber("1 2"), tonumber("-0x10"))
p(tonumber(nil), tonumber("1e"), tonumber("+5"), tonumber("- 5"), tonumber(5, 10), tonumber("8", 10))
p(math.floor(-1.5), math.ceil(-1.5), math.fmod(-5, 3), math.fmod(5, -3), math.modf(-3.7), math.max(1, 5, 3), math.min(4, 2), math.abs(-3))
p(math.frexp(10), math.frexp(-0.3), math.ldexp(0.5, 4), math.log(8, 2), math.log10(1000), math.sqrt(2), math.pi, math.deg(1), math.rad(180), math.atan2(1, 2))
p(1 < 2, 1 <= 1, "a" < "b", "a" < "B", "Z" < "a", "" < "a", "10" < "9", 1 == 1.0, "1" == 1, 0 == -0)
section "random"
math.randomseed(42) p(math.random(), math.random(10), math.random(5, 7), math.random(100), math.random(-5, 5))
math.randomseed(1234.5) p(math.random(), math.random(), math.random(1000000))
math.randomseed(-7) p(math.random(1, 100), math.random(1, 100), math.random(1, 100))
e(math.random, 0) e(math.random, 5, 1)
section "strings"
p(("x"):rep(3), ("ab"):rep(3, ","), ("abc"):sub(2), ("abc"):sub(-2, -1), ("abc"):sub(0), ("abc"):sub(5), ("hello"):byte(1, -1), ("abc"):byte(10), #"a\0b", ("AbC"):lower(), ("AbC"):upper(), ("abc"):reverse())
p(string.char(72, 105), "\65\066\x43\z
   D", 'a\'b', "tab\tq", [[
long
string]], [==[a]]b]==], "a\
b")
p(("hello world"):find("o"), ("hello world"):find("o", 6), ("hello"):find("l+"), ("hello"):find("xyz"), ("a.b"):find(".", 1, true), ("a.b"):find("%."), ("abc"):find("b", -1), ("abc"):find(""), ("abc"):find("", 10), ("abc"):find("", 4))
p(("key = value"):match("^(%w+)%s*=%s*(%w+)$"), ("  trim  "):match("^%s*(.-)%s*$") .. "|", ("2024-01-02"):match("(%d+)-(%d+)-(%d+)"), ("abc"):match("()b()"), ("f(a(b)c)d"):match("%b()"), ("THE (quick) fox"):find("%((%a+)%)"), ("hello"):match(".-(l+)"), ("aaa"):match("a-"), ("aaab"):match("a-b"))
p(("hello world"):gsub("o", "0"), ("hello"):gsub("", "-"), ("abc"):gsub("%w", "%0%0"), ("abc"):gsub("(a)(b)", "%2%1"), ("hello world"):gsub("%w+", string.upper), ("$name is $age"):gsub("%$(%w+)", {name = "bob", age = 5}), ("abc"):gsub("b", function() end), ("aaa"):gsub("a", "b", 2), ("abc"):gsub("^a", "x"), ("a b c"):gsub(" ", "%%"))
p(("THE (quick) fox"):gsub("%f[%a]%a+", function(w) return w:lower() end), ("[test]"):gsub("[%[%]]", ""), ("a-b_c"):gsub("[^%w]", " "), ("x]y"):match("[]]"), ("a^b"):match("[%^]"), ("a-z"):match("[a%-z]+"), ("0x1F"):match("^0[xX](%x+)$"))
for k, v in ("a=1, b=2"):gmatch("(%w+)=(%w+)") do p(k, v) end
for w in ("one two  three"):gmatch("%a+") do p(w) end
for a in ("abc"):gmatch("") do p("[" .. a .. "]") end
p(string.format("%d %5d %-5d| %05d %+d %x %X %#x %o %c", 42, 42, 42, 42, 42, 255, 255, 255, 8, 65))
p(string.format("%f %.2f %10.3f %-10.1f| %e %.3E %g %g %g %G", 3.14159, 3.14159, 3.14159, 3.14159, 12345.678, 0.00012, 1e20, 0.1, 100000, 1e-10))
p(string.format("%s %10s %-10s| %.2s %q %%", "hi", "hi", "hi", "hello", 'a "quoted"\n\0line\1'))
p(string.format("%s %s %s", nil, true, 1.5), string.format("%d", 3.99), string.format("%d", -3.99), string.format("%5.1f|%-8s|%8s", 2.25, "a", "b"), string.format("%i", 7), string.format("%u", 5), string.format("%.0f", 0.5), string.format("%.0f", 1.5), string.format("%g", 1e15), string.format("%.14g", 0.1), string.format("%.3g", 0.00001234), string.format("%a", 1), string.format("%.20f", 0.1), string.format("%5s%%", 5))
e(string.format, "%d", "x") e(string.format, "%y", 1) e(string.rep) e(string.format, "%d")
e(string.find, "a", "[a") e(string.find, "a", "%") e(string.gsub, "a", "(a", "%1") e(string.gsub, "a", "a", "%2") e(string.match, "a", "a)")
section "tables"
local t p(#{nil, 2}, #{1, nil}, #{n = 1}, #{1, 2, nil}, #{nil, nil, 3})
t = {} for i = 1, 10 do t[i] = i end table.remove(t, 1) table.remove(t) table.insert(t, 1, "first") table.insert(t, "last") p(table.concat(t, ","), #t, table.remove(t, 3), table.maxn(t), table.getn(t))
p(table.concat({1, 2, 3}, "-", 2, 3), table.concat({}), table.concat({1, "a", 2.5}), table.remove({}), table.concat({1,2,3}, ", ", 3, 2))
t = {5, 2, 8, 1, 9, 3} table.sort(t) p(table.concat(t, " ")) table.sort(t, function(a, b) return a > b end) p(table.concat(t, " "))
t = {} for i = 1, 40 do t[i] = {k = (i * 7) % 5, i = i} end table.sort(t, function(a, b) return a.k < b.k end) local s = {} for i, v in ipairs(t) do s[i] = v.i end p(table.concat(s, " "))
t = {"banana", "apple", "Cherry", "date"} table.sort(t) p(table.concat(t, " "))
e(table.concat, {1, {}, 3}) e(table.sort, {1, "a"}) e(table.sort, {3, 2, 1, 4, 5, 6, 7, 8}, function() return true end) e(table.insert, {}, 1, 2, 3) e(table.insert, {}) e(table.insert, nil, 1)
t = {10, 20, 30, x = 1} for k, v in pairs(t) do if type(k) == "number" then p(k, v) end end for i, v in ipairs({1, 2, nil, 4}) do p(i, v) end
t = {} t[1.5] = "a" t["1"] = "b" t[1] = "c" t[true] = "d" p(t[1.5], t["1"], t[1], t[true], t[false]) t[2^53] = "big" p(t[2^53]) t[-1] = "neg" p(t[-1]) t[0] = "zero" p(t[-0], #t)
e(function() local t = {} t[nil] = 1 end) e(function() local t = {} t[0/0] = 1 end) e(next, {}, "nope") p(next({})) p(rawequal(t, t), rawget(t, 1), rawset(t, 5, 6) == t, t[5])
t = {} for i = 1, 100 do t[i] = i end for k in pairs(t) do t[k] = nil end p(next(t), #t)
t = {} for i = 10, 1, -1 do t[i] = i end p(#t, table.concat(t, ","))
t = {a = 1, b = 2, c = 3} local n = 0 for k, v in pairs(t) do t[k] = nil n = n + v end p(n, next(t))
t = {[1] = "x", "y", [2] = "z", "w"} p(t[1], t[2])
p(select(-1, 1, 2, 3), select(2, "a", "b", "c")) e(select, 0) e(select, -5, 1) p(unpack({1, 2, 3}, 2)) p(unpack({1, 2, 3}, 2, 5)) p((unpack({1, 2, 3}))) e(unpack, {}, 1, 1e7)
section "scope"
local a, b, c = (function() return 1, 2, 3 end)() p(a, b, c) a, b = b, a p(a, b) local x, y = 1 p(x, y) local i = 1 local arr = {} i, arr[i] = i + 1, 20 p(i, arr[1], arr[2])
local fs = {} for i = 1, 3 do fs[i] = function() i = i + 1 return i end end p(fs[1](), fs[1](), fs[2](), fs[3]())
local function counter() local n = 0 return function() n = n + 1 return n end, function() return n end end local inc, get = counter() inc() inc() p(get())
do local k = 0 while true do k = k + 1 if k % 2 == 0 then continue end if k > 7 then break end p("odd", k) end end
do local k = 0 repeat local z = k k = k + 1 if k == 2 then continue end until z >= 3 p(k) end
for i = 10, 1, -3 do p(i) end for i = 1, 0 do p("never") end for i = 1, 2, 0.5 do p(i) end for i = 3, 1 do p("never") end
e(function() for i = "a", 2 do end end) e(function() for i = 1, {} do end end) e(function() for i = 1, 2, {} do end end) for i = "1", 2 do p("str", i, type(i)) end
do local i = 1 ::top:: if i <= 3 then p("goto", i) i = i + 1 goto top end end
for i = 1, 3 do for j = 1, 3 do if j == 2 then goto next end p(i, j) ::next:: end end
local goto_ = 1 p(goto_)
p(1 and 2, nil and 1, false or "x", nil or false, not nil, not 0, 1 and nil or 3, false == nil, (nil or 1) and 2)
local r = 5 r = r > 3 and r < 10 and "in" or "out" p(r) local s2 = nil s2 = s2 or {} p(type(s2)) local q = {1} q = {q, q[1]} p(#q, q[2])
p(2 ^ 3 ^ 2, -2 ^ 2, not 1 == 2, 1 .. 2 .. 3, "a" .. 1 + 2, 1 + 2 < 4, -3 % 5, 2 * 3 % 4, #"abc" + 1, - -3)
p(8 // comment
  / 2) /* block
comment */ p(1 != 2, true && false, nil || "or", !true, !nil)
local function va(...) local a, b = ... return select("#", ...), a, b, ... end p(va()) p(va(1)) p(va(1, nil, 3)) p((va(1, 2))) p(#{va(1, 2)}, #{va(1, 2), 9})
local function tail(n) if n == 0 then return "done" end return tail(n - 1) end p(tail(100000))
section "errors"
e(error, "msg") e(error, "msg", 0) e(error, {1}) e(error) e(error, nil) e(function() error("here") end) e(function() error("lvl2", 2) end) e(function() error({}) end) e(function() error("zero", 0) end) e(function() error(5) end)
e(function() local x = nil; x.y = 1 end) e(function() local x = nil; return x.y.z end) e(function() local x = {} return x.y.z end) e(function() undefinedfn() end) e(function() local x = {} x.foo() end) e(function() local x = {} x:bar() end) e(function() return #nil end) e(function() return 1 + nil end) e(function() local t = {} return t.x + 1 end) e(function() return "a" + 1 end) e(function() return {} .. "x" end) e(function() local n = nil return "a" .. n end) e(function() return 1 < "2" end) e(function() return {} < {} end) e(function() return nil > 1 end) e(function() return -{} end) e(function() local x = 5 x() end) e(function() return ("x").y.z end) e(function() gg.hh = 1 end) e(function() local u = nil (function() u.x = 1 end)() end)
p(select("#", pcall(error))) p(xpcall(function() error("oops") end, function(m) return "handled: " .. m end)) p(xpcall(function(...) return ... end, print, 1, 2, 3)) p(pcall(pcall, error, "x")) p(pcall(function() return 1, 2, 3 end))
e(assert, false) e(assert, nil, "custom") e(assert, false, {1}) p(assert(1, 2, 3)) e(setmetatable, 1, {}) e(setmetatable, {}) e(ipairs) e(tostring) e(("x").bad)
p(pcall(function() local ok, err = pcall(error, "inner") error("outer " .. err, 0) end)) local function rec() return 1 + rec() end local ok, err = pcall(rec) p(ok, tostring(err):match("stack overflow"))
section "meta"
local mt = {} mt.__index = function(t, k) return k .. "!" end mt.__newindex = function(t, k, v) rawset(t, k, v * 2) end mt.__call = function(self, a, b) return a, b, "called" end mt.__tostring = function() return "OBJ" end mt.__len = function() return 42 end mt.__unm = function() return "neg" end mt.__concat = function(a, b) return "cat" end mt.__eq = function() return true end mt.__lt = function() return true end mt.__le = function() return false end mt.__add = function(a, b) return "add" end mt.__mod = function() return "mod" end
local o, o2 = setmetatable({}, mt), setmetatable({}, mt) p(o.foo) o.x = 5 p(o.x) p(o(1, 2)) p(tostring(o), #o, -o, o .. "x", "x" .. o, 1 .. o, o == o2, o ~= o2, o < o2, o <= o2, o > o2, o + 1, 1 + o, o % 2, rawequal(o, o2)) p(o == 1, 1 == o)
local le = setmetatable({}, {__lt = function() return false end}) local le2 = setmetatable({}, getmetatable(le)) p(le <= le2, le >= le2)
local base = {greet = function(self) return "hi " .. self.name end} base.__index = base local d = setmetatable({name = "d"}, base) p(d:greet()) local dd = setmetatable({name = "dd"}, {__index = d}) p(dd:greet())
local prot = setmetatable({}, {__metatable = "locked"}) p(getmetatable(prot)) e(setmetatable, prot, {}) local ni = setmetatable({}, {__newindex = base}) ni.zork = 7 p(rawget(ni, "zork"), base.zork)
e(function() return o - 1 end) e(function() return setmetatable({}, {}) < setmetatable({}, {}) end) p(("abc"):len(), type(("x").len), #"\u{48}")
section "coroutines"
local co = coroutine.create(function(a, b) p("start", a, b) local c = coroutine.yield(a + b) p("got", c) local d, e = coroutine.yield(c * 2) p("got2", d, e) return "end", 99 end)
p(coroutine.resume(co, 1, 2)) p(coroutine.status(co)) p(coroutine.resume(co, 10)) p(coroutine.resume(co, "x", "y")) p(coroutine.status(co)) p(coroutine.resume(co))
local gen = coroutine.wrap(function() for i = 1, 3 do coroutine.yield(i) end end) p(gen(), gen(), gen(), gen()) e(gen)
co = coroutine.create(function() error("in co") end) p(coroutine.resume(co)) co = coroutine.create(function() local ok, v = pcall(function() local r = coroutine.yield(1) error("after " .. r) end) coroutine.yield(ok, v) return "fin" end) p(coroutine.resume(co)) p(coroutine.resume(co, "resume")) p(coroutine.resume(co)) p(coroutine.running())
co = coroutine.wrap(function() p(type(coroutine.running())) for k in (function() return coroutine.yield("iter") end) do p("k", k) end return "x" end) p(co()) p(co("v1")) p(co(nil)) e(coroutine.yield, 1) e(coroutine.resume, 5) p(select("#", coroutine.resume(coroutine.create(function() end))))
local c1 c1 = coroutine.create(function() p(coroutine.status(c1)) local c2 = coroutine.create(function() p(coroutine.status(c1)) end) coroutine.resume(c2) p(coroutine.resume(c1)) end) coroutine.resume(c1)
section "env"
local function envf() return zzz end setfenv(envf, {zzz = "env"}) p(envf()) p(getfenv(envf).zzz) p(getfenv(1) == _G, getfenv(0) == _G) do local function f() setfenv(1, {p = p}) yyy = 5 p(yyy) end f() p(yyy) end
section "bit"
p(bit.band(0xff, 0x0f), bit.bor(1, 2, 4), bit.bxor(5, 3), bit.bnot(0), bit.lshift(1, 31), bit.rshift(-1, 28), bit.arshift(-16, 2), bit.rol(0x12345678, 8), bit.ror(0x12345678, 8), bit.bswap(0x12345678), bit.tobit(0xffffffff), bit.tohex(255), bit.tohex(255, 4), bit.tohex(-1, -8), bit.band(2^40 + 5, 0xff), bit.tobit(1.5), bit.tobit(2.5), bit.lshift(1, 32))
section "debug"
local info = debug.getinfo(1, "Sl") p(info.short_src, info.currentline, info.what, info.source, info.linedefined) info = debug.getinfo(print) p(info.what, info.short_src, info.currentline) local function named(a, b, ...) local i = debug.getinfo(1, "nSlu") return i.name, i.linedefined, i.nparams, i.isvararg, i.nups end p(named()) p(debug.getinfo(100)) p(type(debug.traceback()), debug.traceback("m"):match("^m\nstack traceback:\n") ~= nil) p(debug.getlocal and debug.getlocal(named, 1)) p(debug.getupvalue and debug.getupvalue(e, 1))
section "misc"
p(type(nil), type(1), type("s"), type({}), type(print), type(true), type(coroutine.create(print))) p(tostring(nil), tostring(true)) p(_VERSION, jit and jit.version_num, jit and jit.os, _G._G == _G) p(os.date("!%Y-%m-%d %H:%M:%S", 86400), os.date("!%A %B %d %j %p %I", 1e9), os.time({year = 2020, month = 1, day = 1, hour = 0}) - os.time({year = 2019, month = 12, day = 31, hour = 0}), os.date("!*t", 0).year, os.date("!%c", 0), os.date("!%x %X", 0))
p(type(newproxy and newproxy(true)), type(collectgarbage("count")))
if file then file.Write("tm_lang.txt", table.concat(out, "\n")) else print(table.concat(out, "\n")) end
