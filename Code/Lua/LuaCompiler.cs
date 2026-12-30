using System;

// turns syntax into instructions for the interpreter
public sealed class LuaCompiler
{
	private const int MAX_DEPTH = 1000;
	private const int MAX_REGISTERS = 60000;
	private const int LIST_BATCH = 64;
	private const int COUNT_REGISTERS = 3;
	private const int UNKNOWN = -1;

	// what a goto or label needs to know, where the target is unknown until its label is found
	private sealed class Block
	{
		public Dictionary<string, int> Labels { get; } = new();
		public List<(string Label, int Jump, int Line)> Jumps { get; } = new();
	}

	private sealed class Loop
	{
		public List<int> Breaks { get; } = new();
		public List<int> Continues { get; } = new();
	}

	private readonly string file;
	private readonly LuaFunctionSource source;
	private readonly List<LuaInstruction> code = new();
	private readonly List<int> lines = new();
	private readonly List<LuaValue> constants = new();
	private readonly Dictionary<LuaValue, int> constant_places = new();
	private readonly List<LuaPrototype> inner = new();
	private readonly Dictionary<(int, int), (string, string)> names = new();
	private readonly Stack<Block> blocks = new();
	private readonly Stack<Loop> loops = new();
	private int free;
	private int most;
	private int depth;
	private int line;

	private LuaCompiler( string file, LuaFunctionSource source )
	{
		this.file = file;
		this.source = source;
	}

	// returns a file as a function, throwing if its source is malformed
	public static LuaPrototype Compile( byte[] contents, string file )
	{
		return new LuaCompiler( file, LuaParser.Parse( contents ) ).Compile();
	}

	private LuaPrototype Compile()
	{
		line = source.Line;

		foreach ( var parameter in source.Parameters )
		{
			parameter.Register = Reserve();
		}

		foreach ( var parameter in source.Parameters )
		{
			Declare( parameter );
		}

		AddBlock( source.Block );
		line = source.LastLine;
		Emit( LuaOp.Return, 0, 1 );

		return new LuaPrototype
		{
			Name = source.Name,
			File = file,
			Line = source.Line,
			LastLine = source.LastLine,
			ParameterCount = source.Parameters.Count,
			ParameterNames = source.Parameters.Select( parameter => parameter.Name ).ToArray(),
			IsVararg = source.IsVararg,
			RegisterCount = most + 1,
			Code = code.ToArray(),
			Lines = lines.ToArray(),
			Constants = constants.ToArray(),
			Texts = constants.Select( constant => constant.String ).ToArray(),
			Inner = inner.ToArray(),
			Captures = source.Captures.Select( capture => (capture.Local is not null, capture.Local?.Register ?? capture.Outer) ).ToArray(),
			CaptureNames = source.Captures.Select( capture => capture.Name ).ToArray(),
			Names = names
		};
	}

	// adds a block's statements, giving back the registers its locals used
	private void AddBlock( LuaBlock block )
	{
		var outside = free;
		AddStatements( block );
		free = outside;
	}

	private void AddStatements( LuaBlock block )
	{
		blocks.Push( new Block() );

		foreach ( var statement in block.Statements )
		{
			line = statement.Line;
			AddStatement( statement );
		}

		EndBlock();
	}

	// connects jumps to the labels of a block, leaving the rest to the blocks around it
	private void EndBlock()
	{
		var block = blocks.Pop();

		foreach ( var jump in block.Jumps )
		{
			if ( block.Labels.TryGetValue( jump.Label, out var target ) )
				SetTarget( jump.Jump, target );
			else if ( blocks.Count > 0 )
				blocks.Peek().Jumps.Add( jump );
			else
				throw new LuaSyntaxException( $"undefined label '{jump.Label}'", jump.Line );
		}
	}

	private void AddStatement( LuaStatement statement )
	{
		switch ( statement )
		{
			case LuaLocalStatement local:
				AddLocals( local );
				break;
			case LuaLocalFunctionStatement function:
				AddLocalFunction( function );
				break;
			case LuaAssignStatement assign:
				AddAssignment( assign );
				break;
			case LuaCallStatement call:
				var outside = free;
				AddCall( (LuaCallExpression)call.Call, 0 );
				free = outside;
				break;
			case LuaDoStatement block:
				AddBlock( block.Block );
				break;
			case LuaWhileStatement loop:
				AddWhile( loop );
				break;
			case LuaRepeatStatement loop:
				AddRepeat( loop );
				break;
			case LuaIfStatement choice:
				AddIf( choice );
				break;
			case LuaCountStatement loop:
				AddCount( loop );
				break;
			case LuaEachStatement loop:
				AddEach( loop );
				break;
			case LuaReturnStatement values:
				AddReturn( values );
				break;
			case LuaBreakStatement:
				FindLoop( "break" ).Breaks.Add( EmitJump( LuaOp.Jump ) );
				break;
			case LuaContinueStatement:
				FindLoop( "continue" ).Continues.Add( EmitJump( LuaOp.Jump ) );
				break;
			case LuaGotoStatement jump:
				blocks.Peek().Jumps.Add( (jump.Label, EmitJump( LuaOp.Loop ), jump.Line) );
				break;
			case LuaLabelStatement label:
				if ( !blocks.Peek().Labels.TryAdd( label.Label, code.Count ) )
					throw new LuaSyntaxException( $"duplicate label '{label.Label}'", label.Line );
				break;
		}
	}

	private Loop FindLoop( string word )
	{
		return loops.TryPeek( out var loop ) ? loop : throw new LuaSyntaxException( $"no loop to {word}", line );
	}

	private void AddLocals( LuaLocalStatement statement )
	{
		var first = free;
		AddValues( statement.Values, statement.Locals.Count );

		for ( var i = 0; i < statement.Locals.Count; i++ )
		{
			statement.Locals[i].Register = first + i;
			Declare( statement.Locals[i] );
		}
	}

	// makes a filled register the home of a local
	private void Declare( LuaLocal local )
	{
		if ( local.IsShared )
			Emit( LuaOp.NewCell, local.Register );
	}

	private void AddLocalFunction( LuaLocalFunctionStatement statement )
	{
		var register = statement.Local.Register = Reserve();

		if ( !statement.Local.IsShared )
		{
			AddTo( statement.Function, register );
			return;
		}

		// the function can call itself, so its variable has to exist first
		Emit( LuaOp.LoadNil, register );
		Emit( LuaOp.NewCell, register );
		var value = Reserve();
		AddTo( statement.Function, value );
		Emit( LuaOp.SetCell, register, value );
		free = value;
	}

	// puts values in new registers, with exactly as many as wanted
	private void AddValues( List<LuaExpression> values, int wanted )
	{
		for ( var i = 0; i < values.Count; i++ )
		{
			var outside = free;

			if ( i == values.Count - 1 && i < wanted - 1 && IsOpen( values[i] ) )
			{
				AddOpen( values[i], wanted - i );
				free = outside;
				Reserve( wanted - i );
				return;
			}

			AddTo( values[i], Reserve() );

			if ( i >= wanted )
				free = outside;
		}

		if ( values.Count < wanted )
		{
			var first = Reserve( wanted - values.Count );
			Emit( LuaOp.LoadNil, first, wanted - values.Count - 1 );
		}
	}

	private void AddAssignment( LuaAssignStatement statement )
	{
		var outside = free;

		if ( statement.Targets.Count == 1 && statement.Values.Count == 1 )
		{
			AddSingleAssignment( statement.Targets[0], statement.Values[0] );
			free = outside;
			return;
		}

		// everything a target needs is copied first, as the assignment may change it
		var places = statement.Targets.Select( target => target is LuaIndexExpression index ? (Table: AddCopy( index.Table ), Key: AddKey( index.Key, true )) : default ).ToList();
		var first = free;
		AddValues( statement.Values, statement.Targets.Count );

		for ( var i = statement.Targets.Count - 1; i >= 0; i-- )
		{
			Store( statement.Targets[i], places[i], first + i );
		}

		free = outside;
	}

	private void AddSingleAssignment( LuaExpression target, LuaExpression value )
	{
		if ( target is LuaLocalExpression { Local.IsShared: false } local )
		{
			// these write their target before they are done reading
			if ( value is LuaLogicalExpression or LuaTableExpression or LuaBracketExpression or LuaCallExpression )
				Emit( LuaOp.Move, local.Local.Register, AddAny( value ) );
			else
				AddTo( value, local.Local.Register );

			return;
		}

		var place = target is LuaIndexExpression index ? (AddAny( index.Table ), AddKey( index.Key, false )) : default;
		Store( target, place, AddAny( value ) );
	}

	// writes a register to a variable or a place in a table
	private void Store( LuaExpression target, (int Table, (int Constant, int Register) Key) place, int value )
	{
		switch ( target )
		{
			case LuaLocalExpression local:
				Emit( local.Local.IsShared ? LuaOp.SetCell : LuaOp.Move, local.Local.Register, value );
				break;
			case LuaCaptureExpression capture:
				Emit( LuaOp.SetCapture, value, capture.Index );
				break;
			case LuaGlobalExpression global:
				Emit( LuaOp.SetGlobal, value, 0, 0, AddConstant( global.Name ) );
				break;
			case LuaIndexExpression index:
				AddName( index.Table, 0 );
				StoreIn( place.Table, place.Key, value );
				break;
		}
	}

	private void StoreIn( int table, (int Constant, int Register) key, int value )
	{
		if ( key.Constant != UNKNOWN )
			Emit( LuaOp.SetField, table, value, 0, key.Constant );
		else
			Emit( LuaOp.SetIndex, table, value, key.Register );
	}

	private void AddWhile( LuaWhileStatement loop )
	{
		var start = code.Count;
		var exits = JumpWhen( loop.Condition, false );
		loops.Push( new Loop() );
		AddBlock( loop.Block );
		SetTargets( loops.Peek().Continues );
		Emit( LuaOp.Loop, 0, 0, 0, start );
		SetTargets( exits );
		SetTargets( loops.Pop().Breaks );
	}

	private void AddRepeat( LuaRepeatStatement loop )
	{
		var start = code.Count;
		var outside = free;
		loops.Push( new Loop() );
		AddStatements( loop.Block );
		SetTargets( loops.Peek().Continues );
		line = loop.Condition.Line;
		var exits = JumpWhen( loop.Condition, true );
		Emit( LuaOp.Loop, 0, 0, 0, start );
		SetTargets( exits );
		SetTargets( loops.Pop().Breaks );
		free = outside;
	}

	private void AddIf( LuaIfStatement choice )
	{
		var ends = new List<int>();

		for ( var i = 0; i < choice.Branches.Count; i++ )
		{
			var (condition, block) = choice.Branches[i];
			line = condition.Line;
			var skips = JumpWhen( condition, false );
			AddBlock( block );

			if ( i < choice.Branches.Count - 1 || choice.Otherwise is not null )
				ends.Add( EmitJump( LuaOp.Jump ) );

			SetTargets( skips );
		}

		if ( choice.Otherwise is not null )
			AddBlock( choice.Otherwise );

		SetTargets( ends );
	}

	private void AddCount( LuaCountStatement loop )
	{
		var first = Reserve( COUNT_REGISTERS );
		AddTo( loop.First, first );
		AddTo( loop.Last, first + 1 );
		AddTo( loop.Step ?? new LuaConstantExpression( loop.Line, 1 ), first + 2 );
		loop.Local.Register = Reserve();
		var start = Emit( LuaOp.CountStart, first );
		Declare( loop.Local );
		loops.Push( new Loop() );
		AddBlock( loop.Block );
		SetTargets( loops.Peek().Continues );
		line = loop.Line;
		Emit( LuaOp.CountNext, first, 0, 0, start + 1 );
		SetTarget( start, code.Count );
		SetTargets( loops.Pop().Breaks );
		free = first;
	}

	private void AddEach( LuaEachStatement loop )
	{
		var first = free;
		AddValues( loop.Values, COUNT_REGISTERS );

		// a call needs room for its function and two arguments
		var locals = Reserve( Math.Max( COUNT_REGISTERS, loop.Locals.Count ) );
		var entry = EmitJump( LuaOp.Jump );
		var start = code.Count;

		for ( var i = 0; i < loop.Locals.Count; i++ )
		{
			loop.Locals[i].Register = locals + i;
			Declare( loop.Locals[i] );
		}

		loops.Push( new Loop() );
		AddBlock( loop.Block );
		SetTargets( loops.Peek().Continues );
		SetTarget( entry, code.Count );
		line = loop.Line;
		Emit( LuaOp.EachCall, first, 0, loop.Locals.Count );
		Emit( LuaOp.EachNext, first, 0, 0, start );
		SetTargets( loops.Pop().Breaks );
		free = first;
	}

	private void AddReturn( LuaReturnStatement statement )
	{
		var first = free;
		var values = statement.Values;

		if ( values.Count == 1 && values[0] is LuaCallExpression call )
		{
			var arguments = AddCallSetup( call );
			line = call.Line;
			Emit( LuaOp.TailCall, first, arguments );

			// reached when what was called is not a lua function that could take this one's place
			Emit( LuaOp.Return, first, 0 );
		}
		else if ( values.Count == 1 && !IsOpen( values[0] ) )
		{
			Emit( LuaOp.Return, AddAny( values[0] ), 2 );
		}
		else
		{
			Emit( LuaOp.Return, first, AddList( values ) );
		}

		free = first;
	}

	// puts values in new registers, returning one more than their number or zero if the last can be any number
	private int AddList( List<LuaExpression> values )
	{
		for ( var i = 0; i < values.Count; i++ )
		{
			if ( i == values.Count - 1 && IsOpen( values[i] ) )
			{
				AddOpen( values[i], UNKNOWN );
				return 0;
			}

			AddTo( values[i], Reserve() );
		}

		return values.Count + 1;
	}

	// returns true if an expression can have any number of values
	private static bool IsOpen( LuaExpression expression )
	{
		return expression is LuaCallExpression or LuaVarargExpression;
	}

	// puts a number of a call's or vararg's values in the next free registers, or all of them if it is unknown
	private void AddOpen( LuaExpression expression, int wanted )
	{
		line = expression.Line;

		if ( expression is LuaCallExpression call )
			AddCall( call, wanted );
		else
			Emit( LuaOp.Vararg, free, 0, wanted + 1 );
	}

	// calls a function in the next free register, where its results go too
	private void AddCall( LuaCallExpression call, int wanted )
	{
		var first = free;
		var arguments = AddCallSetup( call );
		line = call.Line;
		Emit( LuaOp.Call, first, arguments, wanted + 1 );
		free = first;
	}

	// puts a function and its arguments in the next free registers, returning one more than their number or zero for any
	private int AddCallSetup( LuaCallExpression call )
	{
		var target = Reserve();

		if ( call.Method is null )
		{
			AddTo( call.Target, target );
			var arguments = AddList( call.Arguments );
			AddName( call.Target, 0 );
			return arguments;
		}

		var self = AddAny( call.Target );
		free = target + 1;
		Reserve();
		line = call.Line;
		AddName( call.Target, 0 );
		Emit( LuaOp.GetMethod, target, self, 0, AddConstant( call.Method ) );
		var given = AddList( call.Arguments );
		names[(code.Count, 0)] = ("method", call.Method);
		return given == 0 ? 0 : given + 1;
	}

	// returns a register holding a value, which is its own if it is a local
	private int AddAny( LuaExpression expression )
	{
		if ( expression is LuaLocalExpression { Local.IsShared: false } local )
			return local.Local.Register;

		return AddCopy( expression );
	}

	private int AddCopy( LuaExpression expression )
	{
		var register = Reserve();
		AddTo( expression, register );
		return register;
	}

	// returns the constant or register that holds a key
	private (int Constant, int Register) AddKey( LuaExpression key, bool is_copied )
	{
		if ( key is LuaConstantExpression { Value.String: not null } constant )
			return (AddConstant( constant.Value ), 0);

		return (UNKNOWN, is_copied ? AddCopy( key ) : AddAny( key ));
	}

	// puts the value of an expression in a register
	private void AddTo( LuaExpression expression, int target )
	{
		if ( ++depth > MAX_DEPTH )
			throw new LuaSyntaxException( "chunk has too many syntax levels", expression.Line );

		var outside = free;
		line = expression.Line;

		switch ( expression )
		{
			case LuaConstantExpression { Value.IsNil: true }:
				Emit( LuaOp.LoadNil, target );
				break;
			case LuaConstantExpression constant:
				Emit( LuaOp.LoadConstant, target, 0, 0, AddConstant( constant.Value ) );
				break;
			case LuaVarargExpression:
				Emit( LuaOp.Vararg, target, 0, 2 );
				break;
			case LuaFunctionExpression function:
				inner.Add( new LuaCompiler( file, function.Source ).Compile() );
				Emit( LuaOp.Closure, target, 0, 0, inner.Count - 1 );
				break;
			case LuaLocalExpression local:
				if ( local.Local.IsShared )
					Emit( LuaOp.GetCell, target, local.Local.Register );
				else if ( local.Local.Register != target )
					Emit( LuaOp.Move, target, local.Local.Register );
				break;
			case LuaCaptureExpression capture:
				Emit( capture.Source.IsShared ? LuaOp.GetSharedCapture : LuaOp.GetCapture, target, capture.Index );
				break;
			case LuaGlobalExpression global:
				Emit( LuaOp.GetGlobal, target, 0, 0, AddConstant( global.Name ) );
				break;
			case LuaIndexExpression index:
				AddIndex( index, target );
				break;
			case LuaCallExpression call:
				AddCallTo( call, target );
				break;
			case LuaUnaryExpression unary:
				var operand = AddAny( unary.Operand );
				line = unary.Line;
				AddName( unary.Operand, 0 );
				Emit( unary.Operator, target, operand );
				break;
			case LuaBinaryExpression binary:
				AddBinary( binary, target );
				break;
			case LuaConcatExpression concat:
				AddConcat( concat, target );
				break;
			case LuaCompareExpression:
				AddCondition( expression, target );
				break;
			case LuaLogicalExpression logical:
				AddTo( logical.Left, target );
				var end = EmitJump( logical.IsAnd ? LuaOp.JumpIfNot : LuaOp.JumpIf, target );
				AddTo( logical.Right, target );
				SetTarget( end, code.Count );
				break;
			case LuaTableExpression table:
				AddTable( table, target );
				break;
			case LuaBracketExpression bracket:
				AddTo( bracket.Inner, target );
				break;
		}

		free = outside;
		depth--;
	}

	private void AddIndex( LuaIndexExpression index, int target )
	{
		var table = AddAny( index.Table );
		var key = AddKey( index.Key, false );
		line = index.Line;
		AddName( index.Table, 0 );

		if ( key.Constant != UNKNOWN )
			Emit( LuaOp.GetField, target, table, 0, key.Constant );
		else
			Emit( LuaOp.GetIndex, target, table, key.Register );
	}

	private void AddCallTo( LuaCallExpression call, int target )
	{
		// a call can write straight to the last register in use
		if ( target == free - 1 )
			free--;

		var first = free;
		AddCall( call, 1 );

		if ( first != target )
			Emit( LuaOp.Move, target, first );
	}

	private void AddBinary( LuaBinaryExpression binary, int target )
	{
		var left = AddAny( binary.Left );

		if ( binary.Right is LuaConstantExpression { Value.IsNumber: true } constant )
		{
			line = binary.Line;
			AddName( binary.Left, 0 );
			Emit( binary.Operator - LuaOp.Add + LuaOp.AddConstant, target, left, 0, AddConstant( constant.Value ) );
			return;
		}

		var right = AddAny( binary.Right );
		line = binary.Line;
		AddName( binary.Left, 0 );
		AddName( binary.Right, 1 );
		Emit( binary.Operator, target, left, right );
	}

	private void AddConcat( LuaConcatExpression concat, int target )
	{
		var first = free;

		foreach ( var part in concat.Parts )
		{
			AddCopy( part );
		}

		line = concat.Line;

		for ( var i = 0; i < concat.Parts.Count; i++ )
		{
			AddName( concat.Parts[i], i );
		}

		Emit( LuaOp.Concat, target, first, 0, concat.Parts.Count );
	}

	// puts true or false in a register
	private void AddCondition( LuaExpression condition, int target )
	{
		var trues = JumpWhen( condition, true );
		Emit( LuaOp.LoadConstant, target, 0, 0, AddConstant( false ) );
		var end = EmitJump( LuaOp.Jump );
		SetTargets( trues );
		Emit( LuaOp.LoadConstant, target, 0, 0, AddConstant( true ) );
		SetTarget( end, code.Count );
	}

	private void AddTable( LuaTableExpression table, int target )
	{
		var list = table.Entries.Count( entry => entry.Key is null );
		Emit( LuaOp.NewTable, target, Math.Min( list, ushort.MaxValue ), 0, table.Entries.Count - list );
		var first = free;
		var next = 1;

		for ( var i = 0; i < table.Entries.Count; i++ )
		{
			var (key, value) = table.Entries[i];

			if ( key is not null )
			{
				var outside = free;
				var place = AddKey( key, false );
				StoreIn( target, place, AddAny( value ) );
				free = outside;
				continue;
			}

			if ( i == table.Entries.Count - 1 && IsOpen( value ) )
			{
				AddOpen( value, UNKNOWN );
				Emit( LuaOp.SetList, target, first, 0, next );
				return;
			}

			AddCopy( value );

			if ( free - first == LIST_BATCH )
			{
				Emit( LuaOp.SetList, target, first, LIST_BATCH + 1, next );
				next += LIST_BATCH;
				free = first;
			}
		}

		if ( free > first )
			Emit( LuaOp.SetList, target, first, free - first + 1, next );
	}

	// returns jumps that are taken when an expression is true, or when it is false
	private List<int> JumpWhen( LuaExpression expression, bool when )
	{
		var outside = free;

		switch ( expression )
		{
			case LuaBracketExpression bracket:
				return JumpWhen( bracket.Inner, when );
			case LuaConstantExpression constant:
				return constant.Value.IsTrue == when ? new() { EmitJump( LuaOp.Jump ) } : new();
			case LuaUnaryExpression { Operator: LuaOp.Not } not:
				return JumpWhen( not.Operand, !when );
			case LuaLogicalExpression logical:
				return JumpWhen( logical, when );
			case LuaCompareExpression compare:
				return new() { JumpWhen( compare, when ) };
		}

		var value = AddAny( expression );
		free = outside;
		return new() { EmitJump( when ? LuaOp.JumpIf : LuaOp.JumpIfNot, value ) };
	}

	private List<int> JumpWhen( LuaLogicalExpression logical, bool when )
	{
		if ( ++depth > MAX_DEPTH )
			throw new LuaSyntaxException( "chunk has too many syntax levels", logical.Line );

		List<int> jumps;

		// either side alone can decide an "and" to be false or an "or" to be true
		if ( logical.IsAnd != when )
		{
			jumps = JumpWhen( logical.Left, when );
			jumps.AddRange( JumpWhen( logical.Right, when ) );
		}
		else
		{
			var skips = JumpWhen( logical.Left, !when );
			jumps = JumpWhen( logical.Right, when );
			SetTargets( skips );
		}

		depth--;
		return jumps;
	}

	private int JumpWhen( LuaCompareExpression compare, bool when )
	{
		var outside = free;
		var (left, right) = (compare.Left, compare.Right);
		var is_swapped = compare.IsSwapped;

		// a number on the left can only be the constant of the mirrored comparison
		if ( left is LuaConstantExpression { Value.IsNumber: true } && right is not LuaConstantExpression )
		{
			(left, right) = (right, left);
			is_swapped = !is_swapped;
		}

		var a = AddAny( left );
		var is_constant = right is LuaConstantExpression constant && (constant.Value.IsNumber || (compare.Operator == LuaOp.JumpEqual && !constant.Value.IsNil)) && constants.Count < ushort.MaxValue;
		var b = is_constant ? AddConstant( ((LuaConstantExpression)right).Value ) : AddAny( right );
		var op = compare.Operator;
		line = compare.Line;

		if ( is_constant )
			op += is_swapped && op != LuaOp.JumpEqual ? LuaOp.JumpMoreConstant - LuaOp.JumpLess : LuaOp.JumpEqualConstant - LuaOp.JumpEqual;
		else if ( is_swapped )
			(a, b) = (b, a);

		// each comparison is followed by its opposite
		if ( compare.IsNegated == when )
			op++;

		free = outside;
		return EmitJump( op, a, b );
	}

	// returns the place of a constant, adding it if it is new
	private int AddConstant( LuaValue value )
	{
		if ( value.String is { } text )
			value = LuaString.Share( text );

		// the zeros are equal, but not the same number
		if ( value.IsNumber && value.Number == 0 && double.IsNegative( value.Number ) )
		{
			constants.Add( value );
			return constants.Count - 1;
		}

		if ( constant_places.TryGetValue( value, out var place ) )
			return place;

		constants.Add( value );
		constant_places[value] = constants.Count - 1;
		return constants.Count - 1;
	}

	// remembers what the source calls a value the next instruction uses, for its error messages
	private void AddName( LuaExpression expression, int operand )
	{
		(string, string)? name = expression switch
		{
			LuaLocalExpression local => ("local", local.Local.Name),
			LuaCaptureExpression capture => ("upvalue", capture.Name),
			LuaGlobalExpression global => ("global", global.Name),
			LuaIndexExpression { Key: LuaConstantExpression { Value.String: { } key } } => ("field", key.Text),
			LuaCallExpression { Method: { } method } => ("method", method),
			_ => null
		};

		if ( name is { } known )
			names[(code.Count, operand)] = known;
	}

	// returns the first of a run of registers that are not in use
	private int Reserve( int count = 1 )
	{
		var first = free;
		free += count;
		most = Math.Max( most, free );

		if ( free > MAX_REGISTERS )
			throw new LuaSyntaxException( "function or expression too complex", line );

		return first;
	}

	private int Emit( LuaOp op, int a = 0, int b = 0, int d = 0, int c = 0 )
	{
		most = Math.Max( most, a + 1 );
		code.Add( new LuaInstruction { Op = op, A = (ushort)a, B = (ushort)b, D = (ushort)d, C = c } );
		lines.Add( line );
		return code.Count - 1;
	}

	private int EmitJump( LuaOp op, int a = 0, int b = 0 )
	{
		return Emit( op, a, b, 0, UNKNOWN );
	}

	private void SetTarget( int jump, int target )
	{
		code[jump] = code[jump] with { C = target };
	}

	// points jumps at the next instruction
	private void SetTargets( List<int> jumps )
	{
		foreach ( var jump in jumps )
		{
			SetTarget( jump, code.Count );
		}
	}
}
