// gmod's timer library
public sealed class LuaTimers
{
	private sealed class Timer
	{
		public double Delay;
		public double Next;
		public int Left;
		public LuaValue Function;
		public bool IsEndless;
		public bool IsStopped;

		// how long was left when it was paused, or null while it runs
		public double? Paused;
	}

	private readonly ClientLua lua;
	private readonly Dictionary<LuaValue, Timer> timers = new();
	private readonly List<Timer> simple = new();
	private readonly List<(LuaValue Name, Timer Timer)> due = new();

	public LuaTimers( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;

		api.Add( "timer.Create", Create );
		api.Add( "timer.Simple", CreateSimple );
		api.Add( "timer.Exists", call => call.Return( timers.ContainsKey( call[1] ) ) );
		api.Add( "timer.Remove", Remove );
		api.Add( "timer.Destroy", Remove );
		api.Add( "timer.Adjust", Adjust );
		api.Add( "timer.Check", call => call.Return() );
		api.Add( "timer.TimeLeft", call => Find( call ) is { } timer ? call.Return( GetTimeLeft( timer ) ) : call.Return() );
		api.Add( "timer.RepsLeft", call => Find( call ) is { } timer ? call.Return( timer.IsEndless ? -1 : timer.Left ) : call.Return() );
		api.Add( "timer.Start", call => Change( call, Restart ) );
		api.Add( "timer.Stop", call => Change( call, timer => timer.IsStopped = true ) );
		api.Add( "timer.Pause", call => Change( call, Pause ) );
		api.Add( "timer.UnPause", call => Change( call, Continue ) );
		api.Add( "timer.IsPaused", call => call.Return( Find( call )?.Paused is not null ) );
		api.Add( "timer.Toggle", call => Change( call, timer =>
		{
			if ( timer.Paused is null )
				Pause( timer );
			else
				Continue( timer );
		} ) );
	}

	// calls the functions of every timer that is due
	public void Run()
	{
		due.Clear();

		foreach ( var timer in simple )
		{
			if ( IsDue( timer ) )
				due.Add( (default, timer) );
		}

		foreach ( var (_, timer) in due.OrderBy( entry => entry.Timer.Next ) )
		{
			simple.Remove( timer );
			lua.Call( timer.Function );
		}

		due.Clear();

		foreach ( var (name, timer) in timers )
		{
			if ( IsDue( timer ) )
				due.Add( (name, timer) );
		}

		foreach ( var (name, timer) in due.OrderBy( entry => entry.Timer.Next ) )
		{
			// an earlier one may have removed or replaced it
			if ( !timers.TryGetValue( name, out var current ) || current != timer )
				continue;

			timer.Next = lua.Time + timer.Delay;

			if ( !timer.IsEndless && --timer.Left <= 0 )
				timers.Remove( name );

			lua.Call( timer.Function );
		}
	}

	private bool IsDue( Timer timer )
	{
		return !timer.IsStopped && timer.Paused is null && timer.Next <= lua.Time;
	}

	private Timer Find( LuaCall call )
	{
		return timers.GetValueOrDefault( call[1] );
	}

	private int Create( LuaCall call )
	{
		var count = call.Integer( 3 );
		var timer = new Timer { Delay = call.Number( 2 ), Left = count, IsEndless = count <= 0, Function = call.Callable( 4 ) };
		Restart( timer );
		timers[call.Any( 1 )] = timer;
		return call.Return();
	}

	private int CreateSimple( LuaCall call )
	{
		simple.Add( new Timer { Next = lua.Time + call.Number( 1 ), Function = call.Callable( 2 ) } );
		return call.Return();
	}

	private int Remove( LuaCall call )
	{
		timers.Remove( call[1] );
		return call.Return();
	}

	private int Adjust( LuaCall call )
	{
		if ( Find( call ) is not { } timer )
			return call.Return();

		timer.Delay = call.Number( 2 );
		timer.Next = lua.Time + timer.Delay;

		if ( !call[3].IsNil )
		{
			timer.Left = call.Integer( 3 );
			timer.IsEndless = timer.Left <= 0;
		}

		if ( call[4].Function is { } function )
			timer.Function = function;

		return call.Return();
	}

	private int Change( LuaCall call, System.Action<Timer> change )
	{
		if ( Find( call ) is { } timer )
			change( timer );

		return call.Return();
	}

	private double GetTimeLeft( Timer timer )
	{
		// a negative time tells that it is not running
		return timer.Paused is { } left ? -left : timer.Next - lua.Time;
	}

	private void Restart( Timer timer )
	{
		timer.Next = lua.Time + timer.Delay;
		timer.Paused = null;
		timer.IsStopped = false;
	}

	private void Pause( Timer timer )
	{
		timer.Paused ??= timer.Next - lua.Time;
	}

	private void Continue( Timer timer )
	{
		if ( timer.Paused is not { } left )
			return;

		timer.Next = lua.Time + left;
		timer.Paused = null;
	}
}
