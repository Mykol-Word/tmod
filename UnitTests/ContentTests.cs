using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class ContentTests
{
	[TestMethod]
	public void SoundscapesAreReadInOrder()
	{
		var found = Soundscape.ReadAll( "\"town\" { \"dsp\" \"1\" \"playlooping\" { \"volume\" \"0.5\" \"wave\" \"ambient/wind.wav\" \"position\" \"2\" } \"playsoundscape\" { \"name\" \"birds\" \"volume\" \"0.3\" } }\n\"birds\" { \"playrandom\" { \"time\" \"5,20\" \"pitch\" \"90,110\" \"position\" \"random\" \"rndwave\" { \"wave\" \"a.wav\" \"wave\" \"b.wav\" } } }" );
		Assert.AreEqual( 2, found.Count );
		Assert.AreEqual( 0.5f, found[0].Layers[0].Volume.Least );
		Assert.AreEqual( 2, found[0].Layers[0].Place );
		Assert.AreEqual( new SoundscapePart( "birds", (0.3f, 0.3f), 0, null, null ), found[0].Parts[0] );
		Assert.AreEqual( (5f, 20f), found[1].Layers[0].Wait );
		Assert.AreEqual( 1.1f, found[1].Layers[0].Pitch.Most, 0.001f );
		Assert.IsTrue( found[1].Layers[0].IsAnywhere );
		Assert.AreEqual( 2, found[1].Layers[0].Waves.Count );
	}

	[TestMethod]
	public void MapsAreListedLikeInGmod()
	{
		var categories = new MapCategories( "cs_ Counter-Strike\nrp_ Roleplay\ntest_ -\ncredits -\nlobby Alien Swarm" );
		categories.Add( new GamemodeFile( "sandbox", "\"sandbox\" { \"title\" \"Sandbox\" \"maps\" \"^gm_|^gmod_\" }" ) );
		Assert.AreEqual( "Counter-Strike", categories.Find( "cs_office" ) );
		Assert.AreEqual( "Sandbox", categories.Find( "gm_construct" ) );
		Assert.AreEqual( MapCategories.OTHER, categories.Find( "my_gm_map" ) );
		Assert.IsNull( categories.Find( "test_speakers" ) );
		Assert.IsNull( categories.Find( "credits" ) );
	}

	[TestMethod]
	public void GamemodesListTheirSettings()
	{
		var gamemode = new GamemodeFile( "mine", "\"mine\" { \"base\" \"sandbox\" \"menusystem\" \"1\" \"settings\" { 1 { \"name\" \"a\" \"type\" \"CheckBox\" \"default\" \"1\" } 2 { \"name\" \"b\" \"type\" \"choice\" \"choices\" { \"0\" { value \"1\" text \"easy\" } } } } }" );
		Assert.AreEqual( "sandbox", gamemode.Base );
		Assert.IsTrue( gamemode.IsListed );
		Assert.IsTrue( gamemode.Settings[0].IsSwitch );
		Assert.AreEqual( "1", gamemode.Settings[0].Default );
		Assert.AreEqual( ("1", "easy"), gamemode.Settings[1].Choices[0] );
	}

	[TestMethod]
	public void PackagesTellWhereTheirFilesAre()
	{
		byte[] head = [0x34, 0x12, 0xaa, 0x55, 1, 0, 0, 0, 0, 0, 0, 0];
		byte[] entry = [0, 0, 0, 0, 1, 0, 2, 0, 5, 0, 0, 0, 7, 0, 0, 0, 0xff, 0xff, 9];
		var index = new VpkIndex( [.. head, .. "png\0maps/thumb\0gm_construct\0"u8, .. entry, 0, 0, 0] );
		var found = index.Find( "maps/thumb/gm_construct.png" ).Value;
		Assert.AreEqual( (ushort)2, found.Archive );
		Assert.AreEqual( 5u, found.Offset );
		Assert.AreEqual( 7, found.Length );
		CollectionAssert.AreEqual( new byte[] { 9 }, found.Start );
		Assert.IsNull( index.Find( "maps/thumb/other.png" ) );
	}

	[TestMethod]
	public void TexturesAreTurnedAroundTheirMiddle()
	{
		var place = TextureTransform.Parse( "center .5 .5 scale 1.2 1.2 rotate 30 translate 0 0" );
		Assert.AreEqual( 1.0392f, place.U.X, 0.001f );
		Assert.AreEqual( -0.6f, place.U.Y, 0.001f );
		Assert.AreEqual( 0.2804f, place.U.Z, 0.001f );
		Assert.AreEqual( TextureTransform.Identity, TextureTransform.Parse( "" ) );
	}

	[TestMethod]
	public void KeyValuesNest()
	{
		var root = KeyValues.Parse( "// note\n\"A\"\n{\n b \"1 2\" [$win32]\n b 3 [$x360]\n c { d e }\n}\nlast one" );
		Assert.AreEqual( "1 2", root.Find( "a" ).Get( "B" ) );
		Assert.AreEqual( "e", root.Find( "a" ).Find( "c" ).Get( "d" ) );
		Assert.AreEqual( "one", root.Get( "last" ) );
	}

	[TestMethod]
	public void DeepKeyValuesAreRefused()
	{
		Assert.ThrowsException<InvalidDataException>( () => KeyValues.Parse( string.Concat( System.Linq.Enumerable.Repeat( "a {", 1000 ) ) ) );
	}

	[TestMethod]
	public void MaterialsArePatched()
	{
		var files = MakeFiles( new()
		{
			["materials/wall.vmt"] = "LightmappedGeneric { $basetexture \"Brick\\Wall.vtf\" $color \"{255 0 0}\" }",
			["materials/maps/wall.vmt"] = "patch { include materials/wall.vmt insert { $translucent 1 } }",
			["materials/loop.vmt"] = "patch { include materials/loop.vmt }"
		} );

		var material = VmtFile.Load( "maps/wall", files );
		Assert.AreEqual( "lightmappedgeneric", material.Shader );
		Assert.AreEqual( "brick/wall", material.GetTexture( "$basetexture" ) );
		Assert.AreEqual( 1f, material.GetNumbers( "$color" )[0] );
		Assert.IsTrue( material.Is( "$translucent" ) );
		Assert.IsNull( VmtFile.Load( "loop", files ) );
	}

	[TestMethod]
	public void EarlierSourcesWin()
	{
		var files = MakeFiles( new() { ["a.txt"] = "first" } );
		files.Add( MakePak( new() { ["a.txt"] = "second", ["b.txt"] = "third" } ) );
		Assert.AreEqual( "first", Encoding.UTF8.GetString( files.Read( "A.txt" ) ) );
		Assert.AreEqual( "third", Encoding.UTF8.GetString( files.Read( "b.txt" ) ) );
		Assert.IsNull( files.Read( "../a.txt" ) );
	}

	[TestMethod]
	public void StaticPropsAreRead()
	{
		foreach ( var extra in new[] { 0, 4, 20 } )
		{
			var props = BspStaticProp.ReadAll( BuildProps( extra ) );
			Assert.AreEqual( 2, props.Count );
			Assert.AreEqual( "models/a.mdl", props[1].Model );
			Assert.AreEqual( 5f, props[1].Position.X );
			Assert.AreEqual( 3, props[1].Skin );
			Assert.IsTrue( props[1].IsSolid );
			Assert.IsNull( props[0].Fade );
			Assert.AreEqual( 0.25f, props[1].Fade.Value.GetStrength( 250 ) );
			Assert.AreEqual( 0f, props[1].Fade.Value.GetStrength( 300 ) );
		}
	}

	[TestMethod]
	public void CutOffFilesAreRefused()
	{
		var props = BuildProps( 0 );
		Assert.ThrowsException<InvalidDataException>( () => BspStaticProp.ReadAll( props[..^30] ) );
		Assert.ThrowsException<InvalidDataException>( () => new MdlFile( new byte[100] ) );
		Assert.ThrowsException<InvalidDataException>( () => new VtfFile( new byte[100] ) );
		Assert.ThrowsException<InvalidDataException>( () => new ByteView( [255, 255, 255, 127] ).Count( 0, 64 ) );
	}

	private static ContentFiles MakeFiles( Dictionary<string, string> texts )
	{
		var files = new ContentFiles();
		files.Add( MakePak( texts ) );
		return files;
	}

	private static PakFile MakePak( Dictionary<string, string> texts )
	{
		var stream = new MemoryStream();

		using ( var zip = new ZipArchive( stream, ZipArchiveMode.Create, true ) )
		{
			foreach ( var (path, text) in texts )
			{
				using var file = zip.CreateEntry( path ).Open();
				file.Write( Encoding.UTF8.GetBytes( text ) );
			}
		}

		return new PakFile( stream.ToArray() );
	}

	// returns two props of one model, with entries longer than the shortest version by some bytes
	private static byte[] BuildProps( int extra )
	{
		var stream = new MemoryStream();
		var writer = new BinaryWriter( stream );
		writer.Write( 1 );
		writer.Write( Encoding.UTF8.GetBytes( "models\\A.mdl".PadRight( 128, '\0' ) ) );
		writer.Write( 1 );
		writer.Write( (ushort)7 );
		writer.Write( 2 );

		for ( var i = 0; i < 2; i++ )
		{
			var entry = new byte[56 + extra];
			BitConverter.GetBytes( i * 5f ).CopyTo( entry, 0 );
			entry[30] = 6;
			entry[31] = (byte)i;
			entry[32] = 3;
			BitConverter.GetBytes( 100f ).CopyTo( entry, 36 );
			BitConverter.GetBytes( 300f ).CopyTo( entry, 40 );
			writer.Write( entry );
		}

		return stream.ToArray();
	}

	[TestMethod]
	public void AnimationsTellWhatHappensInThemOnThisSide()
	{
		// a sequence with three events after it, of which the second is the server's
		var data = new byte[212 + 3 * 80 + 32];
		BitConverter.GetBytes( 3 ).CopyTo( data, 24 );
		BitConverter.GetBytes( 212 ).CopyTo( data, 28 );

		void Add( int index, float cycle, int number, int type, string options, int name )
		{
			var at = 212 + index * 80;
			BitConverter.GetBytes( cycle ).CopyTo( data, at );
			BitConverter.GetBytes( number ).CopyTo( data, at + 4 );
			BitConverter.GetBytes( type ).CopyTo( data, at + 8 );
			Encoding.UTF8.GetBytes( options ).CopyTo( data, at + 12 );
			BitConverter.GetBytes( name - at ).CopyTo( data, at + 76 );
		}

		var names = 212 + 3 * 80;
		Encoding.UTF8.GetBytes( "AE_MUZZLEFLASH" ).CopyTo( data, names );
		Add( 0, 0, 0, 1024, "SMG1 MUZZLE", names );
		Add( 1, 0.2f, 3001, 0, "", names );
		Add( 2, 0.5f, 5004, 0, "Weapon_X.ClipOut", names );

		CollectionAssert.AreEqual( new[] { new MdlEvent( 0, 21, "AE_MUZZLEFLASH", "SMG1 MUZZLE" ), new MdlEvent( 0.5f, 5004, "", "Weapon_X.ClipOut" ) }, MdlEvent.ReadAll( new ByteView( data ), 0 ) );
	}
}
