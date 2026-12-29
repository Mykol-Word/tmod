using System;

public enum LuaThreadStatus
{
	Suspended,
	Running,

	// waiting for another coroutine it resumed
	Normal,
	Dead
}

// a line of execution with its own stack, which is what lua calls a coroutine
public sealed partial class LuaThread
{
	private const int FIRST_STACK = 256;
	private const int MAX_STACK = 1_000_000;
	private const int MAX_FRAMES = 20_000;
	private const int NATIVE_ROOM = 16;

	// how many functions a traceback has from either end
	private const int SHOWN_FRAMES = 11;

	// up to how many values are quicker to copy one by one
	private const int FEW = 4;
	private const int ALL = -1;
	private const int NONE = -1;

	private readonly bool is_main;
	private LuaValue[] stack = new LuaValue[FIRST_STACK];
	private LuaFrame[] frames = new LuaFrame[8];
	private int frame_count;

	// the first place on the stack nothing uses
	private int top;

	// where the last results end when the caller takes any number of them
	private int open;

	// how many times c# is inside this thread's interpreter
	private int entries;
	private bool is_yielding;
	private int yield_slot;
	private int yield_wanted;

	public LuaRuntime Runtime { get; }
	public LuaThreadStatus Status { get; private set; }

	// the functions that are running, innermost last
	public ReadOnlySpan<LuaFrame> Frames => frames.AsSpan( 0, frame_count );

	public LuaThread( LuaRuntime runtime, bool is_main = false )
	{
		Runtime = runtime;
		this.is_main = is_main;
		Status = is_main ? LuaThreadStatus.Running : LuaThreadStatus.Suspended;
	}

	// makes a coroutine that will run a function
	public LuaThread( LuaRuntime runtime, LuaFunction function ) : this( runtime )
	{
		stack[0] = function;
		top = 1;
	}

	public LuaValue Read( int place )
	{
		return stack[place];
	}

	public ReadOnlySpan<LuaValue> Read( int place, int count )
	{
		return stack.AsSpan( place, count );
	}

	public void Write( int place, in LuaValue value )
	{
		stack[place] = value;
	}

	public void Write( int place, ReadOnlySpan<LuaValue> values )
	{
		// the values may be from the stack that is about to be replaced, which stays readable
		Reserve( place + values.Length );
		values.CopyTo( stack.AsSpan( place ) );
	}

	// calls a function and returns its first result
	public LuaValue Call( in LuaValue function, params ReadOnlySpan<LuaValue> arguments )
	{
		var slot = top;
		var count = CallMany( function, arguments );
		return count > 0 ? stack[slot] : default;
	}

	// calls a function and returns all its results, which are only valid until lua is called again
	public ReadOnlySpan<LuaValue> CallAll( in LuaValue function, params ReadOnlySpan<LuaValue> arguments )
	{
		var slot = top;
		return stack.AsSpan( slot, CallMany( function, arguments ) );
	}

	private int CallMany( in LuaValue function, ReadOnlySpan<LuaValue> arguments )
	{
		var slot = top;
		Reserve( slot + 1 + arguments.Length );
		stack[slot] = function;
		arguments.CopyTo( stack.AsSpan( slot + 1 ) );

		// lua that is running already takes care of what goes wrong in here
		if ( entries > 0 && function.Reference is LuaNative { Kind: LuaNativeKind.Plain } native )
		{
			top = slot + 1 + arguments.Length;
			var count = native.Callback( new LuaCall( this, native, slot + 1, arguments.Length ) );
			top = slot;
			return count;
		}

		try
		{
			return Drive( slot, arguments.Length, false );
		}
		finally
		{
			top = slot;
		}
	}

	// starts or continues a coroutine, returning what it yields or returns and throwing its errors
	public ReadOnlySpan<LuaValue> Resume( ReadOnlySpan<LuaValue> values )
	{
		if ( Status != LuaThreadStatus.Suspended )
			throw new LuaException( Status == LuaThreadStatus.Dead ? "cannot resume dead coroutine" : "cannot resume running coroutine" );

		var previous = Runtime.Running;
		var is_started = is_yielding;
		var slot = is_started ? yield_slot : 1;
		var is_finished = true;
		Write( slot, values );
		previous.Status = LuaThreadStatus.Normal;
		Status = LuaThreadStatus.Running;
		Runtime.Running = this;

		try
		{
			var count = Drive( is_started ? slot : 0, values.Length, is_started );
			is_finished = !is_yielding;
			return stack.AsSpan( is_yielding ? yield_slot + 1 : 0, count );
		}
		finally
		{
			Status = is_finished ? LuaThreadStatus.Dead : LuaThreadStatus.Suspended;
			previous.Status = LuaThreadStatus.Running;
			Runtime.Running = previous;
		}
	}

	// calls what is at a place on the stack, or continues what yielded there, until it is done or yields
	// returns how many values it left in that place
	private int Drive( int slot, int count, bool is_resumed )
	{
		var outside = is_resumed ? 0 : frame_count;
		var is_begun = false;
		var is_done = false;
		Runtime.Enter();
		entries++;

		try
		{
			while ( true )
			{
				Exception error;

				try
				{
					if ( !is_begun )
					{
						is_begun = true;

						if ( is_resumed )
						{
							is_yielding = false;
							Finish( slot, count, yield_wanted );
						}
						else
						{
							Begin( slot, count, ALL );
						}
					}

					if ( frame_count > outside && !is_yielding )
						Run( outside );

					is_done = true;
					return is_yielding ? open - yield_slot - 1 : open - (is_resumed ? 0 : slot);
				}
				catch ( Exception caught ) when ( caught is not LuaTimeoutException )
				{
					error = caught;
				}

				// what failed only leaves the c# stack once its catch is over, so nothing more is done in there
				var placed = Place( error );

				if ( Recover( outside, placed ) )
					continue;

				if ( placed.Traceback == "" )
					placed.Traceback = GetTraceback();

				throw placed;
			}
		}
		finally
		{
			if ( !is_done )
				frame_count = outside;

			entries--;
			Runtime.Leave();
		}
	}

	// calls what is at a place on the stack, which is done at once unless it is written in lua
	private void Begin( int slot, int count, int wanted )
	{
		while ( true )
		{
			switch ( stack[slot].Reference )
			{
				case LuaClosure closure:
					Push( closure, slot, count, wanted );
					return;

				case LuaNative { Kind: LuaNativeKind.Plain } native:
					CallNative( native, slot, count, wanted );
					return;

				case LuaNative { Kind: LuaNativeKind.Yield }:
					Yield( slot, count, wanted );
					return;

				case LuaNative protection:
					var has_handler = protection.Kind == LuaNativeKind.HandledCall;

					if ( count == 0 )
						throw new LuaException( $"bad argument #1 to '{protection.Name}' (value expected)" );

					AddFrame( null, slot, wanted ).Handler = has_handler ? stack[slot + 2] : default;

					// the handler sits between the function and its arguments
					if ( has_handler )
						stack.AsSpan( slot + 3, Math.Max( 0, count - 2 ) ).CopyTo( stack.AsSpan( slot + 2 ) );

					slot++;
					count = Math.Max( 0, count - (has_handler ? 2 : 1) );
					wanted = ALL;
					break;

				default:
					var handler = Runtime.GetEvent( stack[slot], LuaEvent.Call );

					if ( handler.IsNil )
						throw Complain( "call", stack[slot], 0 );

					Reserve( slot + count + 2 );
					stack.AsSpan( slot, count + 1 ).CopyTo( stack.AsSpan( slot + 1 ) );
					stack[slot] = handler;
					count++;
					break;
			}
		}
	}

	// calls a function that is done at once
	private void CallNative( LuaNative native, int slot, int count, int wanted )
	{
		Reserve( slot + count + NATIVE_ROOM );
		top = slot + 1 + count;
		Finish( slot, native.Callback( new LuaCall( this, native, slot + 1, count ) ), wanted );
	}

	// copies values to another place on the stack, from the first on
	private void CopyDown( int from, int to, int count )
	{
		if ( count > FEW )
		{
			stack.AsSpan( from, count ).CopyTo( stack.AsSpan( to ) );
			return;
		}

		for ( var i = 0; i < count; i++ )
		{
			stack[to + i] = stack[from + i];
		}
	}

	// makes a lua function the one that runs next
	private void Push( LuaClosure closure, int slot, int count, int wanted )
	{
		var prototype = closure.Prototype;
		var parameters = prototype.ParameterCount;
		var first = slot + 1;
		Runtime.Spend();

		if ( prototype.IsVararg )
			first += count;

		Reserve( first + prototype.RegisterCount );

		if ( prototype.IsVararg )
			stack.AsSpan( slot + 1, Math.Min( count, parameters ) ).CopyTo( stack.AsSpan( first ) );

		for ( var i = count; i < parameters; i++ )
		{
			stack[first + i] = default;
		}

		var frame = AddFrame( closure, slot, wanted );
		frame.First = first;
		frame.Position = 0;
		frame.ExtraFirst = slot + 1 + parameters;
		frame.ExtraCount = prototype.IsVararg ? Math.Max( 0, count - parameters ) : 0;
	}

	private LuaFrame AddFrame( LuaClosure closure, int slot, int wanted )
	{
		if ( frame_count >= MAX_FRAMES )
			throw new LuaException( "stack overflow" );

		if ( frame_count == frames.Length )
			Array.Resize( ref frames, frames.Length * 2 );

		var frame = frames[frame_count++] ??= new LuaFrame();
		frame.Closure = closure;
		frame.Slot = slot;
		frame.Wanted = wanted;
		frame.Target = NONE;
		frame.IsProtected = closure is null;
		return frame;
	}

	// gives the results of a call to whoever wanted them, ending any protected call that was waiting for them
	private void Finish( int slot, int count, int wanted )
	{
		while ( true )
		{
			if ( wanted == ALL )
				open = slot + count;

			for ( var i = count; i < wanted; i++ )
			{
				stack[slot + i] = default;
			}

			if ( frame_count == 0 || !frames[frame_count - 1].IsProtected || frames[frame_count - 1].Slot != slot - 1 )
				return;

			var protection = frames[--frame_count];
			slot = protection.Slot;
			wanted = protection.Wanted;
			stack[slot] = true;
			count++;
		}
	}

	// ends the innermost protected call with an error, returning false if there is none to end
	private bool Recover( int outside, LuaException error )
	{
		var index = frame_count - 1;

		while ( index >= outside && !frames[index].IsProtected )
		{
			index--;
		}

		if ( index < outside )
			return false;

		var protection = frames[index];
		var value = error.Value;

		if ( !protection.Handler.IsNil )
			value = Handle( protection.Handler, value );

		frame_count = index;
		stack[protection.Slot] = false;
		stack[protection.Slot + 1] = value;
		Finish( protection.Slot, 2, protection.Wanted );
		return true;
	}

	// lets an error handler change an error while what failed is still on the stack
	private LuaValue Handle( in LuaValue handler, in LuaValue error )
	{
		top = GetTop();

		try
		{
			return Call( handler, error );
		}
		catch ( LuaException failure )
		{
			return failure.Value;
		}
	}

	// returns the end of what the running function may use
	private int GetTop()
	{
		var frame = frames[frame_count - 1];
		return Math.Max( top, frame.IsProtected ? frame.Slot + 2 : frame.First + frame.Prototype.RegisterCount );
	}

	private void Yield( int slot, int count, int wanted )
	{
		if ( is_main || entries > 1 )
			throw new LuaException( "attempt to yield across C-call boundary" );

		is_yielding = true;
		yield_slot = slot;
		yield_wanted = wanted;
		open = slot + 1 + count;
	}

	// returns an error with the line it happened on
	private LuaException Place( Exception error )
	{
		return error switch
		{
			LuaException { IsPlaced: true } known => known,
			LuaException known => new LuaException( new LuaValue( new LuaString( GetPlace( 1 ) + known.Message ) ) ),
			_ => new LuaException( new LuaValue( new LuaString( $"{GetPlace( 1 )}{error.Message} ({error.GetType().Name})" ) ) )
		};
	}

	// returns what the innermost lua function calls the function it is calling, or null if it has no name
	public (string Kind, string Name)? FindCallName()
	{
		return frame_count > 0 && frames[frame_count - 1].IsCalling ? frames[frame_count - 1].FindName( 0 ) : null;
	}

	// returns the file and line of a function, where one is the innermost, or nothing if it is not lua
	public string GetPlace( int level )
	{
		if ( level > frame_count || level < 1 )
			return "";

		var frame = frames[frame_count - level];
		return frame.IsProtected ? "" : $"{frame.Prototype.File}:{frame.Line}: ";
	}

	// returns the functions that are running, one per line
	public string GetTraceback()
	{
		var lines = new List<string>();

		for ( var i = frame_count - 1; i >= 0; i-- )
		{
			// leaves out the middle of deep recursion
			if ( i >= SHOWN_FRAMES && frame_count - i > SHOWN_FRAMES )
			{
				lines.Add( "\t..." );
				i = SHOWN_FRAMES;
				continue;
			}

			var frame = frames[i];

			if ( frame.IsProtected )
				lines.Add( "\t[C]: in function 'pcall'" );
			else
				lines.Add( $"\t{frame.Prototype.File}:{frame.Line}: in {Describe( frame.Prototype )}" );
		}

		return string.Join( '\n', lines );
	}

	private static string Describe( LuaPrototype prototype )
	{
		return prototype.IsFile ? "main chunk" : prototype.Name != "" ? $"function '{prototype.Name}'" : $"function <{prototype.File}:{prototype.Line}>";
	}

	// makes sure the stack reaches a place, keeping what is on it
	private void Reserve( int end )
	{
		if ( end + NATIVE_ROOM <= stack.Length )
			return;

		if ( end > MAX_STACK )
			throw new LuaException( "stack overflow" );

		Array.Resize( ref stack, Math.Max( end + NATIVE_ROOM, stack.Length * 2 ) );
	}
}
