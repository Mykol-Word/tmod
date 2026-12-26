using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class LuaLexerTests
{
	[TestMethod]
	public void GmodOperatorsBecomeLuaOnes()
	{
		Assert.AreEqual( "not a and b or c ~= d", Join( "!a && b || c != d" ) );
	}

	[TestMethod]
	public void EveryCommentStyleIsSkipped()
	{
		Assert.AreEqual( "a b c", Join( "a -- one\n--[[ two\n]] b // three\n/* four */ c --[==[ ]] ]==]" ) );
	}

	[TestMethod]
	public void OldMacLinesEndComments()
	{
		var tokens = LuaLexer.Tokenize( Encoding.Latin1.GetBytes( "a -- one\rb\r\nc" ) );
		Assert.AreEqual( "a b c", Join( "a -- one\rb\r\nc" ) );
		CollectionAssert.AreEqual( new[] { 1, 2, 3 }, tokens.Take( 3 ).Select( token => token.Line ).ToArray() );
	}

	[TestMethod]
	public void StringsAreDecoded()
	{
		Assert.AreEqual( "a\nA\u00ff]]", Join( "'a\\n\\65\\xff' [=[\n]]]=]", "" ) );
	}

	[TestMethod]
	public void NumbersKeepTheirText()
	{
		Assert.AreEqual( "0xFF 1e-5 .5 3", Join( "0xFF 1e-5 .5 3" ) );
	}

	[TestMethod]
	public void LinesAreCountedThroughLongStrings()
	{
		Assert.AreEqual( 4, LuaLexer.Tokenize( Encoding.Latin1.GetBytes( "[[\n\n]]\nx" ) )[1].Line );
	}

	[TestMethod]
	public void UnfinishedSourceThrows()
	{
		foreach ( var source in new[] { "'a", "[[a", "'\\x4", "@" } )
		{
			Assert.ThrowsException<LuaSyntaxException>( () => Join( source ), source );
		}
	}

	// returns the text of every token in the source
	private static string Join( string source, string separator = " " )
	{
		var tokens = LuaLexer.Tokenize( Encoding.Latin1.GetBytes( source ) );
		return string.Join( separator, tokens.SkipLast( 1 ).Select( token => token.Text ) );
	}
}
