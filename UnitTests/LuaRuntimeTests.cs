using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class LuaRuntimeTests
{
	// returns everything a script prints
	private static string Run( string source, long limit = 10_000_000, string file = "test.lua" )
	{
		var output = new StringBuilder();
		var runtime = new LuaRuntime { Limit = limit, OnPrint = line => output.Append( line ).Append( '\n' ) };
		runtime.Globals["CompileString"] = runtime.MakeFunction( "CompileString", Compile );
		runtime.Globals["type"] = runtime.MakeFunction( "type", GetTypeName );
		runtime.Call( runtime.Load( Encoding.Latin1.GetBytes( source ), file ) );
		return output.ToString().TrimEnd( '\n' );
	}

	// names types like gmod's own lua does, which wraps the engine's function
	private static int GetTypeName( LuaCall call )
	{
		return call.Return( call.Any( 1 ).Type == LuaType.Userdata ? "UserData" : call.Any( 1 ).TypeName );
	}

	private static int Compile( LuaCall call )
	{
		try
		{
			return call.Return( call.Runtime.Load( Encoding.Latin1.GetBytes( call.String( 1 ) ), call.String( 2 ) ) );
		}
		catch ( LuaSyntaxException error )
		{
			return call.Return( $"{call.String( 2 )}:{error.Line}: {error.Reason}" );
		}
	}

	// runs a script whose output on a real gmod server was recorded beside it
	private static void CompareToGmod( string name, [CallerFilePath] string here = "" )
	{
		var folder = Path.Combine( Path.GetDirectoryName( here ), "lua" );
		var expected = File.ReadAllText( Path.Combine( folder, $"{name}.txt" ) ).ReplaceLineEndings( "\n" ).TrimEnd().Split( '\n' );
		var actual = Run( File.ReadAllText( Path.Combine( folder, $"{name}.lua" ) ).ReplaceLineEndings( "\n" ), file: $"lua/tm_{name}.lua" ).TrimEnd().Split( '\n' );

		for ( var i = 0; i < Math.Min( expected.Length, actual.Length ); i++ )
		{
			Assert.AreEqual( expected[i], actual[i], $"line {i + 1}" );
		}

		Assert.AreEqual( expected.Length, actual.Length );
	}

	[TestMethod]
	public void LanguageMatchesGmod()
	{
		CompareToGmod( "language" );
	}

	[TestMethod]
	public void SyntaxErrorsMatchGmod()
	{
		CompareToGmod( "syntax" );
	}

	[TestMethod]
	public void EndlessLoopIsStopped()
	{
		foreach ( var loop in new[] { "while true do end", "::a:: goto a", "repeat until false", "local function f() return f() end f()", "for i = 1, math.huge do end", "pcall(function() while true do end end) print('escaped')", "string.rep('a', 5000):find(string.rep('.-', 50) .. 'b')" } )
		{
			Assert.ThrowsException<LuaTimeoutException>( () => Run( loop, 100_000 ), loop );
		}
	}

	[TestMethod]
	public void DeepNestingIsAnError()
	{
		foreach ( var source in new[] { new string( '(', 100_000 ), "x = " + new string( '{', 100_000 ), "x = " + string.Join( "+", Enumerable.Repeat( "a", 100_000 ) ), "f" + string.Concat( Enumerable.Repeat( "()", 100_000 ) ), string.Concat( Enumerable.Repeat( "do ", 100_000 ) ) } )
		{
			Assert.ThrowsException<LuaSyntaxException>( () => Run( source ), source[..10] );
		}
	}

	[TestMethod]
	public void EndlessRecursionIsAnError()
	{
		foreach ( var source in new[] { "local function f() f() end f()", "local t = setmetatable({}, {}) getmetatable(t).__index = function(t, k) return t[k] end return t.x", "local function f() pcall(f) error('x') end f()", "local function f() string.gsub('a', 'a', f) end f()", "local function f() coroutine.wrap(f)() end f()" } )
		{
			Assert.ThrowsException<LuaException>( () => Run( source ), source );
		}
	}

	[TestMethod]
	public void RuntimeWorksAfterAnError()
	{
		var runtime = new LuaRuntime { Limit = 10_000 };

		for ( var i = 0; i < 1000; i++ )
		{
			Assert.ThrowsException<LuaException>( () => runtime.Call( runtime.Load( "local function f(n) if n == 0 then error('x') end f(n - 1) return 1 end f(20)"u8.ToArray(), "a" ) ) );
		}

		Assert.AreEqual( 3, runtime.Call( runtime.Load( "return 1 + 2"u8.ToArray(), "a" ) ).Number );
	}

	[TestMethod]
	public void TableActsLikeADictionary()
	{
		var random = new Random( 5 );

		for ( var round = 0; round < 300; round++ )
		{
			var table = new LuaTable();
			var model = new Dictionary<string, double>();
			var range = random.Next( 3, 60 );

			for ( var i = 0; i < 300; i++ )
			{
				var number = random.Next( -2, range );
				LuaValue key = random.Next( 5 ) == 0 ? $"k{number}" : (double)number;
				LuaValue value = random.Next( 3 ) == 0 ? LuaValue.Nil : (double)i;
				table[key] = value;

				if ( value.IsNil )
					model.Remove( key.TypeName + key );
				else
					model[key.TypeName + key] = i;
			}

			var found = new Dictionary<string, double>();
			var at = LuaValue.Nil;

			while ( table.Next( ref at, out var value ) )
			{
				Assert.IsTrue( found.TryAdd( at.TypeName + at, value.Number ) );
				Assert.AreEqual( value.Number, table[at].Number );
			}

			CollectionAssert.AreEquivalent( model, found );
			Assert.IsTrue( table.Length == 0 || !table[table.Length].IsNil );
			Assert.IsTrue( table[table.Length + 1].IsNil );
		}
	}
}
