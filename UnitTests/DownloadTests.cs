using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class DownloadTests
{
	// "print( 'hi' ) " twenty times, packed by the reference lzma encoder
	private const string PACKED = "5d00008000ffffffffffffffff00381c89568c0b9958dbba87bbf427064fe2a5ee4c8bffff04340000";
	// a thousand "a" and the same text, packed by the reference bzip2 encoder
	private const string BZIP2 = "425a68393141592653597ecbf52d0000479181c0e020615400008000082000508068002954d03434c1304dc9d13827a4d89ab6ecba2649f13b27346b44d1327e2ee48a70a120fd97ea5a";
	private static readonly string UNPACKED = string.Concat( Enumerable.Repeat( "print( 'hi' ) ", 20 ) );

	[TestMethod]
	public void LzmaMatchesTheReferenceEncoder()
	{
		Assert.AreEqual( UNPACKED, Encoding.ASCII.GetString( Lzma.Decompress( Convert.FromHexString( PACKED ) ) ) );
	}

	[TestMethod]
	public void LuaFilesAreCheckedAgainstTheirHash()
	{
		var files = new LuaFiles();
		var hash = SHA256.HashData( Encoding.ASCII.GetBytes( UNPACKED ) );
		files.Add( "lua/test.lua", [.. hash, .. Convert.FromHexString( PACKED )] );
		Assert.AreEqual( UNPACKED.Length - 1, files.Files["LUA/test.lua"].Length );

		hash[0] ^= 1;
		Assert.ThrowsException<InvalidDataException>( () => files.Add( "lua/bad.lua", [.. hash, .. Convert.FromHexString( PACKED )] ) );
	}

	[TestMethod]
	public void Bzip2MatchesTheReferenceEncoder()
	{
		var packed = Convert.FromHexString( BZIP2 );
		var unpacked = Bzip2.Decompress( packed, 100000 );
		Assert.AreEqual( new string( 'a', 1000 ) + UNPACKED, Encoding.ASCII.GetString( unpacked ) );
		Assert.ThrowsException<InvalidDataException>( () => Bzip2.Decompress( packed, 1000 ) );
		Assert.ThrowsException<InvalidDataException>( () => Bzip2.Decompress( packed[..40], 100000 ) );
	}

	[TestMethod]
	public void LzssCopiesEarlierOutput()
	{
		// a literal "ab", a copy of 4 bytes from 2 back, then the end marker
		byte[] packed = [0x4c, 0x5a, 0x53, 0x53, 6, 0, 0, 0, 0b1100, (byte)'a', (byte)'b', 0x00, 0x13, 0x00, 0x00];
		Assert.AreEqual( "ababab", Encoding.ASCII.GetString( Lzss.Decompress( packed ) ) );
	}

	[TestMethod]
	public void StringTableNamesReuseRecentOnes()
	{
		var writer = new BitWriter();
		WriteEntry( writer, 0, 0, "models/a.mdl" );
		WriteEntry( writer, 0, 7, "b.mdl" );
		var table = new StringTable( "modelprecache", 1024, 0 );
		table.Update( new BitReader( writer.ToArray() ), 2 );
		CollectionAssert.AreEqual( new[] { "models/a.mdl", "models/b.mdl" }, table.Entries.Select( entry => entry.Name ).ToArray() );
	}

	// some servers write every name in small letters
	[TestMethod]
	public void StringTableNamesAreFoundInAnyCase()
	{
		var writer = new BitWriter();
		WriteEntry( writer, 0, 0, "" );
		WriteEntry( writer, 0, 0, "openmenu" );
		var table = new StringTable( "networkstring", 1024, 0 );
		table.Update( new BitReader( writer.ToArray() ), 2 );
		Assert.AreEqual( 1, table.Find( "OpenMenu" ) );
	}

	// writes the next entry, whose name starts with part of an earlier one if a length is given
	private static void WriteEntry( BitWriter writer, uint history, uint shared, string name )
	{
		writer.WriteBit( true );
		writer.WriteBit( true );
		writer.WriteBit( shared > 0 );

		if ( shared > 0 )
		{
			writer.WriteBits( history, 5 );
			writer.WriteBits( shared, 5 );
		}

		writer.WriteString( name );
		writer.WriteBit( false );
	}
}
