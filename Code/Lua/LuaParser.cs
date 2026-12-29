using System;

// turns tokens into syntax, deciding which variables each name means
public sealed class LuaParser
{
	private const int MAX_DEPTH = 200;
	private const int MAX_LOCALS = 200;
	private const int UNARY_PRIORITY = 8;
	private const int CONCAT_PRIORITY = 5;
	private const int COMPARE_PRIORITY = 3;

	// how tightly each operator holds on to its left and right
	private static readonly Dictionary<string, (int Left, int Right, LuaOp Operator)> BINARY = new()
	{
		["or"] = (1, 1, default),
		["and"] = (2, 2, default),
		["<"] = (COMPARE_PRIORITY, 3, LuaOp.JumpLess),
		[">"] = (COMPARE_PRIORITY, 3, LuaOp.JumpLess),
		["<="] = (COMPARE_PRIORITY, 3, LuaOp.JumpLessEqual),
		[">="] = (COMPARE_PRIORITY, 3, LuaOp.JumpLessEqual),
		["=="] = (COMPARE_PRIORITY, 3, LuaOp.JumpEqual),
		["~="] = (COMPARE_PRIORITY, 3, LuaOp.JumpEqual),
		[".."] = (CONCAT_PRIORITY, 4, LuaOp.Concat),
		["+"] = (6, 6, LuaOp.Add),
		["-"] = (6, 6, LuaOp.Subtract),
		["*"] = (7, 7, LuaOp.Multiply),
		["/"] = (7, 7, LuaOp.Divide),
		["%"] = (7, 7, LuaOp.Modulo),
		["^"] = (10, 9, LuaOp.Power)
	};

	private sealed class Scope
	{
		public Scope Outer { get; init; }
		public LuaFunctionSource Source { get; init; }
		public List<LuaLocal> Locals { get; } = new();
	}

	private readonly List<LuaToken> tokens;
	private Scope scope;
	private int position;
	private int depth;

	private LuaToken Current => tokens[position];

	private LuaParser( List<LuaToken> tokens )
	{
		this.tokens = tokens;
	}

	// returns the syntax of a file, throwing if it is malformed
	public static LuaFunctionSource Parse( byte[] file )
	{
		var parser = new LuaParser( LuaLexer.Tokenize( file ) );
		var source = new LuaFunctionSource { IsVararg = true, Name = "main chunk" };
		parser.scope = new Scope { Source = source };
		source.Block = parser.ReadBlock();

		if ( parser.Current.Type != LuaTokenType.End )
			throw parser.Fail( "'<eof>' expected" );

		source.LastLine = parser.Current.Line;
		return source;
	}

	// reads statements up to a word that ends a block, forgetting the locals they add
	private LuaBlock ReadBlock( Action after = null )
	{
		Enter();
		var outside = scope.Locals.Count;
		var statements = new List<LuaStatement>();

		while ( !IsBlockEnd() )
		{
			var statement = ReadStatement();
			Accept( ";" );

			if ( statement is not null )
				statements.Add( statement );

			if ( statement is LuaReturnStatement or LuaBreakStatement or LuaContinueStatement )
				break;
		}

		// a loop's condition still sees the locals in its block
		after?.Invoke();
		scope.Locals.RemoveRange( outside, scope.Locals.Count - outside );
		depth--;
		return new LuaBlock( statements );
	}

	private bool IsBlockEnd()
	{
		return Current.Type == LuaTokenType.End || (Current.Type == LuaTokenType.Keyword && Current.Text is "end" or "else" or "elseif" or "until");
	}

	// returns the next statement, or null for a lone semicolon
	private LuaStatement ReadStatement()
	{
		var line = Current.Line;

		if ( Accept( ";" ) )
			return null;

		if ( Accept( "::" ) )
		{
			var label = ReadName();
			Expect( "::" );
			return new LuaLabelStatement( line, label );
		}

		// goto is still allowed as a name
		if ( Current.Type == LuaTokenType.Name && Current.Text == "goto" && tokens[position + 1].Type == LuaTokenType.Name )
		{
			position++;
			return new LuaGotoStatement( line, ReadName() );
		}

		if ( Current.Type != LuaTokenType.Keyword )
			return ReadExpressionStatement();

		var word = Current.Text;
		position++;

		switch ( word )
		{
			case "if":
				return ReadIf( line );
			case "while":
				return ReadWhile( line );
			case "do":
				var block = ReadBlock();
				ExpectEnd( "do", line );
				return new LuaDoStatement( line, block );
			case "for":
				return ReadFor( line );
			case "repeat":
				return ReadRepeat( line );
			case "function":
				return ReadFunctionStatement( line );
			case "local":
				return Accept( "function" ) ? ReadLocalFunction( line ) : ReadLocal( line );
			case "return":
				return new LuaReturnStatement( line, IsBlockEnd() || Is( ";" ) ? new() : ReadExpressions() );
			case "break":
				return new LuaBreakStatement( line );
			case "continue":
				return new LuaContinueStatement( line );
			default:
				position--;
				throw Fail( "unexpected symbol" );
		}
	}

	private LuaStatement ReadIf( int line )
	{
		var branches = new List<(LuaExpression, LuaBlock)>();
		LuaBlock otherwise = null;

		do
		{
			var condition = ReadExpression();
			Expect( "then" );
			branches.Add( (condition, ReadBlock()) );
		}
		while ( Accept( "elseif" ) );

		if ( Accept( "else" ) )
			otherwise = ReadBlock();

		ExpectEnd( "if", line );
		return new LuaIfStatement( line, branches, otherwise );
	}

	private LuaStatement ReadWhile( int line )
	{
		var condition = ReadExpression();
		Expect( "do" );
		var block = ReadBlock();
		ExpectEnd( "while", line );
		return new LuaWhileStatement( line, condition, block );
	}

	private LuaStatement ReadRepeat( int line )
	{
		LuaExpression condition = null;

		var block = ReadBlock( () =>
		{
			Expect( "until" );
			condition = ReadExpression();
		} );

		return new LuaRepeatStatement( line, block, condition );
	}

	// reads a loop that counts, or one that goes through what a function returns
	private LuaStatement ReadFor( int line )
	{
		var names = new List<string> { ReadName() };

		if ( Accept( "=" ) )
		{
			var first = ReadExpression();
			Expect( "," );
			var last = ReadExpression();
			var step = Accept( "," ) ? ReadExpression() : null;
			var counter = ReadLoopBlock( names, line, out var count_block );
			return new LuaCountStatement( line, counter[0], first, last, step, count_block );
		}

		while ( Accept( "," ) )
		{
			names.Add( ReadName() );
		}

		if ( !Accept( "in" ) )
			throw Fail( names.Count == 1 ? "'=' or 'in' expected" : "'in' expected" );

		var values = ReadExpressions();
		var locals = ReadLoopBlock( names, line, out var block );
		return new LuaEachStatement( line, locals, values, block );
	}

	// reads the inside of a loop, where its variables can be used
	private List<LuaLocal> ReadLoopBlock( List<string> names, int line, out LuaBlock block )
	{
		Expect( "do" );
		var outside = scope.Locals.Count;
		var locals = names.Select( Declare ).ToList();
		block = ReadBlock();
		scope.Locals.RemoveRange( outside, scope.Locals.Count - outside );
		ExpectEnd( "for", line );
		return locals;
	}

	// reads function a.b:c() as an assignment
	private LuaStatement ReadFunctionStatement( int line )
	{
		var name = ReadName();
		var target = Resolve( name, line );
		var is_method = false;

		while ( !is_method && (Is( "." ) || Is( ":" )) )
		{
			is_method = Is( ":" );
			position++;
			var key = ReadName();
			name += (is_method ? ":" : ".") + key;
			target = new LuaIndexExpression( line, target, new LuaConstantExpression( line, key ) );
		}

		var function = ReadFunction( line, is_method );
		function.Source.Name = name;
		MarkAssigned( target );
		return new LuaAssignStatement( line, new() { target }, new() { function } );
	}

	private LuaStatement ReadLocalFunction( int line )
	{
		var name = ReadName();
		var local = Declare( name );
		var function = ReadFunction( line, false );
		function.Source.Name = name;

		// one that calls itself is made before its variable has it
		local.IsAssigned |= local.IsCaptured;
		return new LuaLocalFunctionStatement( line, local, function );
	}

	private LuaStatement ReadLocal( int line )
	{
		var names = new List<string>();

		do
		{
			names.Add( ReadName() );
		}
		while ( Accept( "," ) );

		// the new locals cannot be seen by their own values
		var values = Accept( "=" ) ? ReadExpressions() : new();
		return new LuaLocalStatement( line, names.Select( Declare ).ToList(), values );
	}

	// reads a call or an assignment
	private LuaStatement ReadExpressionStatement()
	{
		var line = Current.Line;
		var first = ReadSuffixed();

		if ( !Is( "=" ) && !Is( "," ) )
			return first is LuaCallExpression ? new LuaCallStatement( line, first ) : throw Fail( "'=' expected" );

		if ( first is LuaCallExpression )
			throw Fail( "unexpected symbol" );

		var targets = new List<LuaExpression> { first };

		while ( Accept( "," ) )
		{
			targets.Add( ReadSuffixed() );
		}

		if ( targets.Any( target => target is not (LuaLocalExpression or LuaCaptureExpression or LuaGlobalExpression or LuaIndexExpression) ) )
			throw Fail( "syntax error" );

		foreach ( var target in targets )
		{
			MarkAssigned( target );
		}

		Expect( "=" );

		return new LuaAssignStatement( line, targets, ReadExpressions() );
	}

	// notes that a variable does not keep its first value
	private static void MarkAssigned( LuaExpression target )
	{
		if ( target is LuaLocalExpression local )
			local.Local.IsAssigned = true;
		else if ( target is LuaCaptureExpression capture )
			capture.Source.IsAssigned = true;
	}

	private List<LuaExpression> ReadExpressions()
	{
		var expressions = new List<LuaExpression>();

		do
		{
			expressions.Add( ReadExpression() );
		}
		while ( Accept( "," ) );

		return expressions;
	}

	// reads an expression up to an operator that holds on less tightly than the limit
	private LuaExpression ReadExpression( int limit = 0 )
	{
		Enter();
		var left = ReadUnary();

		while ( Current.Type is LuaTokenType.Symbol or LuaTokenType.Keyword && BINARY.TryGetValue( Current.Text, out var priority ) && priority.Left > limit )
		{
			var token = Current;
			position++;
			left = Combine( token, priority.Operator, left, ReadExpression( priority.Right ) );
		}

		depth--;
		return left;
	}

	private LuaExpression ReadUnary()
	{
		var line = Current.Line;

		foreach ( var (text, code) in new[] { ("not", LuaOp.Not), ("-", LuaOp.Negate), ("#", LuaOp.Length) } )
		{
			if ( !Accept( text ) )
				continue;

			var operand = ReadExpression( UNARY_PRIORITY );

			if ( code == LuaOp.Negate && operand is LuaConstantExpression { Value.IsNumber: true } number )
				return new LuaConstantExpression( line, -number.Value.Number );

			return new LuaUnaryExpression( line, code, operand );
		}

		return ReadSimple();
	}

	// returns what an operator makes of two values
	private static LuaExpression Combine( LuaToken token, LuaOp code, LuaExpression left, LuaExpression right )
	{
		switch ( token.Text )
		{
			case "and" or "or":
				return new LuaLogicalExpression( token.Line, token.Text == "and", left, right );
			case "<" or "<=" or ">" or ">=" or "==" or "~=":
				return new LuaCompareExpression( token.Line, code, token.Text == "~=", token.Text[0] == '>', left, right );
			case "..":
				var parts = right is LuaConcatExpression rest ? rest.Parts : new() { right };
				parts.Insert( 0, left );
				return new LuaConcatExpression( token.Line, parts );
		}

		if ( left is LuaConstantExpression { Value.IsNumber: true } a && right is LuaConstantExpression { Value.IsNumber: true } b )
			return new LuaConstantExpression( token.Line, LuaArithmetic.Calculate( code, a.Value.Number, b.Value.Number ) );

		return new LuaBinaryExpression( token.Line, code, left, right );
	}

	private LuaExpression ReadSimple()
	{
		var token = Current;

		switch ( token.Type )
		{
			case LuaTokenType.Number:
				position++;
				return LuaNumber.TryParse( token.Text, out var number ) ? new LuaConstantExpression( token.Line, number ) : throw new LuaSyntaxException( $"malformed number near '{token.Text}'", token.Line );
			case LuaTokenType.String:
				position++;
				return new LuaConstantExpression( token.Line, token.Text );
			case LuaTokenType.Keyword when token.Text is "nil" or "true" or "false":
				position++;
				return new LuaConstantExpression( token.Line, token.Text == "nil" ? LuaValue.Nil : token.Text == "true" );
			case LuaTokenType.Keyword when token.Text == "function":
				position++;
				return ReadFunction( token.Line, false );
		}

		if ( Accept( "..." ) )
			return scope.Source.IsVararg ? new LuaVarargExpression( token.Line ) : throw new LuaSyntaxException( "cannot use '...' outside a vararg function near '...'", token.Line );

		return Is( "{" ) ? ReadTable() : ReadSuffixed();
	}

	// reads a name or bracketed expression with any fields and calls after it
	private LuaExpression ReadSuffixed()
	{
		var line = Current.Line;
		LuaExpression value;

		if ( Accept( "(" ) )
		{
			value = new LuaBracketExpression( line, ReadExpression() );
			Expect( ")" );
		}
		else
		{
			value = Current.Type == LuaTokenType.Name ? Resolve( ReadName(), line ) : throw Fail( "unexpected symbol" );
		}

		while ( true )
		{
			line = Current.Line;

			if ( Accept( "." ) )
			{
				value = new LuaIndexExpression( line, value, new LuaConstantExpression( line, ReadName() ) );
			}
			else if ( Accept( "[" ) )
			{
				value = new LuaIndexExpression( line, value, ReadExpression() );
				Expect( "]" );
			}
			else if ( Accept( ":" ) )
			{
				var method = ReadName();
				value = new LuaCallExpression( line, value, method, ReadArguments() );
			}
			else if ( Is( "(" ) || Is( "{" ) || Current.Type == LuaTokenType.String )
			{
				value = new LuaCallExpression( line, value, null, ReadArguments() );
			}
			else
			{
				return value;
			}
		}
	}

	// reads what a function is called with, which may be a lone string or table
	private List<LuaExpression> ReadArguments()
	{
		if ( Current.Type == LuaTokenType.String )
			return new() { ReadSimple() };

		if ( Is( "{" ) )
			return new() { ReadTable() };

		if ( !Accept( "(" ) )
			throw Fail( "function arguments expected" );

		if ( Accept( ")" ) )
			return new();

		var arguments = ReadExpressions();
		Expect( ")" );
		return arguments;
	}

	private LuaExpression ReadTable()
	{
		var line = Current.Line;
		var entries = new List<(LuaExpression, LuaExpression)>();
		Expect( "{" );

		while ( !Is( "}" ) )
		{
			LuaExpression key = null;

			if ( Accept( "[" ) )
			{
				key = ReadExpression();
				Expect( "]" );
				Expect( "=" );
			}
			else if ( Current.Type == LuaTokenType.Name && tokens[position + 1] is { Type: LuaTokenType.Symbol, Text: "=" } )
			{
				key = new LuaConstantExpression( Current.Line, ReadName() );
				Expect( "=" );
			}

			entries.Add( (key, ReadExpression()) );

			if ( !Accept( "," ) && !Accept( ";" ) )
				break;
		}

		Expect( "}" );
		return new LuaTableExpression( line, entries );
	}

	// reads a function from its parameters on
	private LuaFunctionExpression ReadFunction( int line, bool is_method )
	{
		var source = new LuaFunctionSource { Line = line };
		scope = new Scope { Outer = scope, Source = source };

		if ( is_method )
			source.Parameters.Add( Declare( "self" ) );

		Expect( "(" );

		if ( !Is( ")" ) )
			ReadParameters( source );

		Expect( ")" );
		source.Block = ReadBlock();
		source.LastLine = Current.Line;
		ExpectEnd( "function", line );
		scope = scope.Outer;
		return new LuaFunctionExpression( line, source );
	}

	private void ReadParameters( LuaFunctionSource source )
	{
		do
		{
			if ( Accept( "..." ) )
			{
				source.IsVararg = true;
				return;
			}

			if ( Current.Type != LuaTokenType.Name )
				throw Fail( "<name> or '...' expected" );

			source.Parameters.Add( Declare( ReadName() ) );
		}
		while ( Accept( "," ) );
	}

	private LuaLocal Declare( string name )
	{
		if ( scope.Locals.Count >= MAX_LOCALS )
			throw Fail( "too many local variables" );

		var local = new LuaLocal { Name = name };
		scope.Locals.Add( local );
		return local;
	}

	// returns the variable a name means
	private LuaExpression Resolve( string name, int line )
	{
		if ( FindLocal( scope, name ) is { } local )
			return new LuaLocalExpression( line, local );

		var capture = FindCapture( scope, name );
		return capture >= 0 ? new LuaCaptureExpression( line, capture, name, scope.Source.Captures[capture].Source ) : new LuaGlobalExpression( line, name );
	}

	private static LuaLocal FindLocal( Scope scope, string name )
	{
		return scope.Locals.FindLast( local => local.Name == name );
	}

	// returns which of a function's captures a name is, adding it if an outer function has it, or -1
	private static int FindCapture( Scope scope, string name )
	{
		var captures = scope.Source.Captures;

		if ( scope.Outer is null )
			return -1;

		var local = FindLocal( scope.Outer, name );
		var outer = local is null ? FindCapture( scope.Outer, name ) : -1;

		if ( local is null && outer < 0 )
			return -1;

		var known = captures.FindIndex( capture => capture.Local == local && capture.Outer == outer );

		if ( known >= 0 )
			return known;

		if ( local is not null )
			local.IsCaptured = true;

		captures.Add( new LuaCapture( name, local, outer, local ?? scope.Outer.Source.Captures[outer].Source ) );
		return captures.Count - 1;
	}

	private string ReadName()
	{
		if ( Current.Type != LuaTokenType.Name )
			throw Fail( "'<name>' expected" );

		return tokens[position++].Text;
	}

	// returns true if a symbol or keyword comes next
	private bool Is( string text )
	{
		return Current.Type is LuaTokenType.Symbol or LuaTokenType.Keyword && Current.Text == text;
	}

	private bool Accept( string text )
	{
		if ( !Is( text ) )
			return false;

		position++;
		return true;
	}

	private void Expect( string text )
	{
		if ( !Accept( text ) )
			throw Fail( $"'{text}' expected" );
	}

	private void ExpectEnd( string opener, int line )
	{
		if ( !Accept( "end" ) )
			throw Fail( line == Current.Line ? "'end' expected" : $"'end' expected (to close '{opener}' at line {line})" );
	}

	// goes one level deeper, throwing before the nesting could exhaust the stack
	private void Enter()
	{
		if ( ++depth > MAX_DEPTH )
			throw Fail( "chunk has too many syntax levels" );
	}

	private LuaSyntaxException Fail( string message )
	{
		return new LuaSyntaxException( $"{message} near '{(Current.Type == LuaTokenType.End ? "<eof>" : Current.Text)}'", Current.Line );
	}
}
