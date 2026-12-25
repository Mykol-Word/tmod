using System;

// the console commands of gmod's engine that scripts and servers use on players
public static class EngineCommands
{
	private static readonly Dictionary<string, PlayerButtons> BUTTONS = new()
	{
		["attack"] = PlayerButtons.Attack,
		["attack2"] = PlayerButtons.Attack2,
		["jump"] = PlayerButtons.Jump,
		["duck"] = PlayerButtons.Duck,
		["use"] = PlayerButtons.Use,
		["reload"] = PlayerButtons.Reload,
		["speed"] = PlayerButtons.Speed,
		["walk"] = PlayerButtons.Walk,
		["zoom"] = PlayerButtons.Zoom
	};

	// makes the commands work, given what holds a button down or lets go of it
	public static void Add( ConVars console, SoundView sounds, EffectView effects, Hearing hearing, Action<PlayerButtons, bool> hold )
	{
		console.AddCommand( "r_cleardecals", _ => effects.RemoveDecals() );
		console.AddCommand( "stopsound", _ => sounds.StopAll() );
		console.AddCommand( "play", arguments => sounds.PlayOwn( string.Join( ' ', arguments ) ) );
		console.AddCommand( "dsp_player", arguments => hearing.Set( arguments.FirstOrDefault().ToInt() ) );
		console.AddCommand( "connect", arguments => JoinOffer.Ask( arguments.FirstOrDefault() ?? "" ) );
		console.AddCommand( "retry", _ => ServerSession.Retry() );
		console.AddCommand( "disconnect", _ => ServerSession.Disconnect() );

		foreach ( var (name, button) in BUTTONS )
		{
			console.AddCommand( $"+{name}", _ => hold( button, true ) );
			console.AddCommand( $"-{name}", _ => hold( button, false ) );
		}
	}
}
