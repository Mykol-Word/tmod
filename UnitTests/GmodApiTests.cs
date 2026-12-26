using System;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class GmodApiTests
{
	private const double TOLERANCE = 0.0001;

	// somewhere files come from that has only one
	private sealed record OneFile( string Path, string Text ) : IContentSource
	{
		public IEnumerable<string> Files => [Path];

		public bool Contains( string path )
		{
			return path == Path;
		}

		public byte[] Read( string path )
		{
			return Encoding.ASCII.GetBytes( Text );
		}
	}

	// returns lua on a client that is not on any server
	private static ClientLua Make( StringBuilder output )
	{
		var lua = new ClientLua( new GameClient( _ => { }, null, "" ), new MemoryFolder(), new MemoryFolder() );
		lua.OnPrint += line => output.Append( line ).Append( '\n' );
		lua.OnWarning += line => output.Append( line ).Append( '\n' );
		lua.RunText( """
			local engine_type = type
			function type( value ) return engine_type( value ) == "userdata" and getmetatable( value ).MetaName or engine_type( value ) end
			""", "type.lua" );
		return lua;
	}

	// returns everything a script prints
	private static string Run( string source )
	{
		var output = new StringBuilder();
		Make( output ).RunText( source, "test.lua" );
		return output.ToString().TrimEnd( '\n' );
	}

	// runs a script whose output on a real gmod server was recorded beside it, where numbers may differ in their last digit
	private static void CompareToGmod( string name, [CallerFilePath] string here = "" )
	{
		var folder = Path.Combine( Path.GetDirectoryName( here ), "lua" );
		var expected = File.ReadAllText( Path.Combine( folder, $"{name}.txt" ), Encoding.Latin1 ).ReplaceLineEndings( "\n" ).TrimEnd().Split( '\n' );
		var output = new StringBuilder();
		var lua = Make( output );
		lua.RunText( File.ReadAllText( Path.Combine( folder, $"{name}.lua" ), Encoding.Latin1 ).ReplaceLineEndings( "\n" ), $"lua/tm_{name}.lua" );
		var actual = output.ToString().ReplaceLineEndings( "\n" ).TrimEnd().Split( '\n' );

		for ( var i = 0; i < Math.Min( expected.Length, actual.Length ); i++ )
		{
			Assert.IsTrue( IsSame( expected[i], actual[i] ), $"line {i + 1}\n{expected[i]}\n{actual[i]}" );
		}

		Assert.AreEqual( expected.Length, actual.Length );
	}

	private static bool IsSame( string expected, string actual )
	{
		var (left, right) = (expected.Split( [' ', '\t', ',', '[', ']'] ), actual.Split( [' ', '\t', ',', '[', ']'] ));

		if ( left.Length != right.Length )
			return false;

		for ( var i = 0; i < left.Length; i++ )
		{
			// gmod does not always know what a function is called
			if ( left[i] == right[i] || (left[i] == "'?'" && right[i].StartsWith( '\'' )) )
				continue;

			if ( !double.TryParse( left[i], CultureInfo.InvariantCulture, out var a ) || !double.TryParse( right[i], CultureInfo.InvariantCulture, out var b ) || Math.Abs( a - b ) > TOLERANCE * Math.Max( 1, Math.Abs( a ) ) )
				return false;
		}

		return true;
	}

	// shared scripts offer files on both sides
	[TestMethod]
	public void OfferingFilesDoesNothingHere()
	{
		Assert.AreEqual( "0", Run( "resource.AddFile( 'a.txt' ) print( select( '#', resource.AddSingleFile( 'b.txt' ) ) )" ) );
	}

	[TestMethod]
	public void VectorsMatchGmod()
	{
		CompareToGmod( "vectors" );
	}

	[TestMethod]
	public void UtilMatchesGmod()
	{
		CompareToGmod( "util" );
	}

	[TestMethod]
	public void RepeatingGesturesGoRoundAndEaseOut()
	{
		var gesture = Gesture.ReadAll( "# note\nACT_TEST 4 left/1 0:1,2,3,uf 0.5:3,2,1,df duck 1:0.5 2:0.5" )["ACT_TEST"];
		var (from, to, share, weight) = gesture.Find( gesture.Tracks[0], 0.45f + 1.75f );

		Assert.AreEqual( (1, 0, 0.5f, 1f), (from, to, MathF.Round( share, 3 ), weight) );
		Assert.AreEqual( 0.5f, gesture.Find( gesture.Tracks[1], 3 ).Weight );
		Assert.AreEqual( 0f, gesture.Find( gesture.Tracks[1], 4 ).Weight );
	}

	[TestMethod]
	public void ReplacedArgumentsKeepTheirPlace()
	{
		Assert.AreEqual( "abc", Run( "local function f( t ) t = string.lower( t ) return t end print( f( 'ABC' ) )" ) );
	}

	[TestMethod]
	public void InsertTellsWhere()
	{
		Assert.AreEqual( "3", Run( "local t = { 1, 2 } print( table.insert( t, 5 ) )" ) );
	}

	[TestMethod]
	public void ModelsRememberTheirFields()
	{
		Assert.AreEqual( "3\tfalse", Run( "local m = ClientsideModel( 'models/error.mdl' ) m.Foo = 3 print( m.Foo, m.Bar ~= nil )" ) );
	}

	[TestMethod]
	public void CompressedTextComesBack()
	{
		Assert.AreEqual( "true", Run( "local s = string.rep( 'some text ', 5000 ) .. 'end' print( util.Decompress( util.Compress( s ) ) == s )" ) );
	}

	[TestMethod]
	public void DatabaseRemembersRows()
	{
		var output = Run( """
			sql.Query( "CREATE TABLE scores ( name TEXT PRIMARY KEY, points INTEGER )" )
			sql.Query( "INSERT INTO scores VALUES ( 'a', 5 ), ( 'b', 9 )" )
			sql.Query( "UPDATE scores SET points = points + 1 WHERE name = 'a'" )
			local rows = sql.Query( "SELECT name, points FROM scores ORDER BY points DESC" )
			print( #rows, rows[1].name, rows[2].points )
			""" );
		Assert.AreEqual( "2\tb\t6", output );
	}

	[TestMethod]
	public void DatabaseKnowsTheTime()
	{
		var output = Run( """
			sql.Query( "CREATE TABLE visits ( name TEXT, at DATETIME DEFAULT CURRENT_TIMESTAMP )" )
			sql.Query( "INSERT INTO visits ( name ) VALUES ( 'a' )" )
			print( #sql.Query( "SELECT at FROM visits" )[1].at, sql.Query( "SELECT STRFTIME( '%Y-%m', '2024-05-06 07:08:09' ) AS month FROM visits" )[1].month )
			""" );
		Assert.AreEqual( "19\t2024-05", output );
	}

	// addons rely on these not failing for what is not there
	[TestMethod]
	public void MissingEntitiesAnswerWhatTheyAre()
	{
		Assert.AreEqual( "false\tfalse\tnil\tnil", Run( "print( NULL:IsPlayer(), NULL:IsWorld(), NULL:GetTable(), ( FindMetaTable( 'Entity' ).GetTable( nil ) ) )" ) );
	}

	[TestMethod]
	public void ModulesCanBeInsideOthers()
	{
		Assert.AreEqual( "3\ttrue", Run( "module( 'math.extra', package.seeall ) function Three() return 3 end print( math.extra.Three(), math.floor ~= nil )" ) );
	}

	[TestMethod]
	public void ScriptsHearWhenTheirListsOfEntitiesAreOld()
	{
		var output = Run( """
			function InvalidateInternalEntityCache( is_player ) print( is_player ) end
			ents.CreateClientProp():Remove()
			""" );
		Assert.AreEqual( "false\nfalse", output );
	}

	[TestMethod]
	public void SeeThroughEntitiesKeepTheirColour()
	{
		var type = ClassLayout.Parse( ClassTables.TEXT ).Classes.Single( type => type.Name == "CSprite" );
		var source = new Entity( 5, 9, type );
		source.Values = new PropertyValue[type.Properties.Count];
		source.Values[type.FindSlot( "m_clrRender" )] = new PropertyValue { Int = unchecked((int)0x96EDF5F8) };
		Assert.AreEqual( 0x96EDF5F8, EntityApi.GetColour( new LuaEntity { Source = source } ) );
	}

	[TestMethod]
	public void GamemodesListTheirSettings()
	{
		var output = new StringBuilder();
		var lua = Make( output );
		lua.Files.Add( new OneFile( "gamemodes/cars/cars.txt", """
			"cars" { "base" "base" "settings" { 1 { "name" "cars_fast" "help" "faster cars" "type" "CheckBox" "default" "1" } } }
			""" ) );
		lua.ConVars.AddGamemode( "cars" );
		lua.RunText( "local setting = GetConVar_Internal( 'cars_fast' ) print( setting:GetBool(), setting:GetHelpText() )", "test.lua" );
		Assert.AreEqual( "true\tfaster cars\n", output.ToString() );
	}

	[TestMethod]
	public void MaterialProxiesColourEntities()
	{
		var output = new StringBuilder();
		var lua = Make( output );
		lua.Files.Add( new OneFile( "materials/shirt.vmt", """
			"VertexLitGeneric" { "$basetexture" "shirt" "$color2" "[1 1 1]" "Proxies" { "PlayerColor" { "resultVar" "$color2" } "Sine" { "resultVar" "$alpha" } } }
			""" ) );
		lua.RunText( """
			matproxy = {}
			function matproxy.ShouldOverrideProxy( name ) return name == "PlayerColor" end
			function matproxy.Init( name, id, material, values ) print( name, values.resultvar ) end
			function matproxy.Call( id, material, entity ) material:SetVector( "$color2", Vector( 0, 0.5, 1 ) ) end
			""", "test.lua" );
		var colour = lua.MaterialProxies.GetColours( lua.Materials.Find( "shirt" ), lua.Entities.Create( "prop" ) ).Tint;
		Assert.AreEqual( new System.Numerics.Vector3( 0, 0.5f, 1 ), colour );
		Assert.AreEqual( "PlayerColor\t$color2\n", output.ToString() );
	}

	[TestMethod]
	public void DockedPanelsShareTheirParent()
	{
		var output = Run( """
			local parent = vgui.Create( "Panel" ) parent:SetSize( 100, 80 )
			local top = vgui.Create( "Panel", parent ) top:SetTall( 20 ) top:Dock( 4 )
			local rest = vgui.Create( "Panel", parent ) rest:Dock( 1 )
			parent:InvalidateLayout( true )
			local x, y = rest:GetPos()
			print( top:GetWide(), top:GetTall(), y, rest:GetTall() )
			""" );
		Assert.AreEqual( "100\t20\t20\t60", output );
	}

	[TestMethod]
	public void PanelsAreNotAskedBeforeTheyArePrepared()
	{
		var output = Run( """
			local parent = vgui.Create( "Panel" )
			parent:GetTable().OnChildAdded = function() print( "added" ) end
			vgui.Create( "Panel", parent )
			parent:Prepare()
			vgui.Create( "Panel", parent )
			""" );
		Assert.AreEqual( "added", output );
	}

	[TestMethod]
	public void EarlyLayoutsLeaveTheStyleForLater()
	{
		var output = Run( """
			local panel = vgui.Create( "Panel" )
			panel:GetTable().ApplySchemeSettings = function() print( "styled" ) end
			panel:InvalidateLayout( true )
			print( "ready" )
			panel:Prepare()
			panel:InvalidateLayout( true )
			panel:InvalidateLayout( true )
			""" );
		Assert.AreEqual( "ready\nstyled", output );
	}

	[TestMethod]
	public void EndlessScriptsAreReported()
	{
		StringAssert.Contains( Run( "while true do end" ), "ERROR" );
	}

	[TestMethod]
	public void ChangedScriptsRunAgain()
	{
		var output = new StringBuilder();
		var client = new GameClient( _ => { }, null, "" );
		client.Lua.Set( "lua/used.lua", "print( 'old' )"u8.ToArray() );
		client.Lua.Set( "lua/unused.lua", "print( 'unused' )"u8.ToArray() );
		var lua = new ClientLua( client, new MemoryFolder(), new MemoryFolder() );
		lua.OnPrint += line => output.Append( line ).Append( ' ' );

		lua.Include( "used.lua" );
		client.Lua.Set( "lua/used.lua", "print( 'new' )"u8.ToArray() );
		lua.Reload( "lua/used.lua" );
		lua.Reload( "lua/unused.lua" );

		Assert.AreEqual( "old new", output.ToString().Trim() );
	}

	// as printed by a real server
	[TestMethod]
	public void ErrorsInIncludedFilesDoNotStopOthers()
	{
		var output = new StringBuilder();
		var client = new GameClient( _ => { }, null, "" );
		client.Lua.Set( "lua/bad.lua", "print( 'in' ) local x = nil x.y = 1"u8.ToArray() );
		client.Lua.Set( "lua/outer.lua", "print( 'before' ) print( 'after', include( 'bad.lua' ) ) print( pcall( include, 'bad.lua' ) )"u8.ToArray() );
		var lua = new ClientLua( client, new MemoryFolder(), new MemoryFolder() );
		var errors = 0;
		lua.OnPrint += line => output.Append( line ).Append( ' ' );
		lua.OnWarning += _ => errors++;

		lua.Include( "outer.lua" );

		Assert.AreEqual( "before in after in true ", output.ToString().Replace( "\t", "" ) );
		Assert.AreEqual( 1, errors );
	}

	[TestMethod]
	public void UnderscoresSortBeforeLetters()
	{
		var scripts = new LuaScripts( new Dictionary<string, byte[]> { ["lua/autorun/pointshop.lua"] = [], ["addons/libk/lua/autorun/_libk.lua"] = [], ["lua/autorun/Zoo.lua"] = [] } );
		CollectionAssert.AreEqual( new[] { "_libk.lua", "pointshop.lua", "Zoo.lua" }, scripts.GetFiles( "autorun" ) );
	}

	[TestMethod]
	public void LongPagesAreReadToTheirEnd()
	{
		var links = string.Concat( Enumerable.Repeat( $"<li><a href='{new string( 'x', 200 )}'>addon</a></li>", 100 ) );
		Assert.IsTrue( WebPanelApi.ReadText( $"<ul>{links}</ul><p>the end</p>" ).EndsWith( "the end" ) );
	}

	[TestMethod]
	public void HelpersIncludeBesideTheFileBeingRun()
	{
		var output = new StringBuilder();
		var client = new GameClient( _ => { }, null, "" );
		client.Lua.Set( "lua/helper/helper.lua", "function Shared() include( 'shared.lua' ) end"u8.ToArray() );
		client.Lua.Set( "lua/helper/shared.lua", "print( 'wrong' )"u8.ToArray() );
		client.Lua.Set( "lua/thing/init.lua", "Shared()"u8.ToArray() );
		client.Lua.Set( "lua/thing/shared.lua", "print( 'right' )"u8.ToArray() );
		var lua = new ClientLua( client, new MemoryFolder(), new MemoryFolder() );
		lua.OnPrint += line => output.Append( line );

		lua.Include( "helper/helper.lua" );
		lua.Include( "thing/init.lua" );

		Assert.AreEqual( "right", output.ToString() );
	}

	[TestMethod]
	public void PictureLettersAreEditedWhole()
	{
		var editor = new TextEditor();
		editor.Insert( "a😀b" );
		editor.Step( false, false );
		editor.Step( false, false );
		Assert.AreEqual( 1, editor.Caret );

		editor.Delete( true );
		Assert.AreEqual( "ab", editor.Text );

		editor.Insert( "😀" );
		editor.Delete( false );
		Assert.AreEqual( "ab", editor.Text );
	}

	[TestMethod]
	public void DupesAreKeptAndFound()
	{
		var output = new StringBuilder();
		var data = new MemoryFolder();
		var lua = new ClientLua( new GameClient( _ => { }, null, "" ), data, new MemoryFolder() );
		lua.OnPrint += line => output.Append( line ).Append( ' ' );

		lua.RunText( """
			local packed = "\x5D\0\0\x01\xFFrest"
			engine.WriteDupe( packed, "picture" )
			local name = file.Find( "dupes/*.dupe", "MOD", "datedesc" )[1]
			print( engine.OpenDupe( "dupes/" .. name ).data == packed )
			print( engine.OpenDupe( "dupes/../" .. name ), engine.OpenDupe( "dupes/none.dupe" ) )
			engine.WriteSave( "contents", "../My save" )
			""", "test.lua" );

		Assert.AreEqual( "true nil\tnil", output.ToString().Trim() );
		Assert.AreEqual( "my save.gms", data.GetFiles( "saves" ).Single() );

		CreationApi.DeleteDupe( lua, CreationApi.GetDupes( lua ).Single() );
		Assert.IsFalse( data.GetFiles( "dupes" ).Any() );
	}

	[TestMethod]
	public void HiddenPanelsDoNotKeepTheKeyboard()
	{
		var output = new StringBuilder();
		var lua = new ClientLua( new GameClient( _ => { }, null, "" ), new MemoryFolder(), new MemoryFolder() );
		lua.OnPrint += line => output.Append( line ).Append( ' ' );

		lua.RunText( """
			window = vgui.Create( "Panel" )
			window:MakePopup()
			middle = vgui.Create( "Panel", window )
			entry = vgui.Create( "TextEntry", middle )
			entry:RequestFocus()
			print( vgui.GetKeyboardFocus() == entry )
			window:SetVisible( false )
			middle:SetVisible( false )
			window:SetVisible( true )
			entry:RequestFocus()
			""", "test.lua" );
		lua.Panels.Think();
		lua.RunText( "print( vgui.GetKeyboardFocus() )", "test.lua" );

		Assert.AreEqual( "true nil", output.ToString().Trim() );
		Assert.IsTrue( lua.Panels.WantsKeyboard );

		lua.RunText( "window:Remove() loose = vgui.Create( 'TextEntry' ) loose:RequestFocus()", "test.lua" );
		lua.Panels.Think();
		Assert.IsFalse( lua.Panels.WantsKeyboard );
	}
}
