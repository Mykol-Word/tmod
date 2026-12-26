using System;

// plays what other players say, and sends what this one says while they hold the key for it
public sealed class VoiceView : Component
{
	private const int RATE = 24000;
	private const int LEVEL = 75;
	private const float SILENCE_SECONDS = 0.4f;
	private const string VOLUME = "voice_volume";
	private const string SHOWS_ICONS = "mp_show_voice_icons";
	private const float ICON_HEIGHT = 16f;

	private sealed class Speaker
	{
		public SoundStream Stream { get; init; }
		public SoundHandle Handle { get; init; }
		public bool HasPlace { get; set; }
		public RealTimeSince LastWord { get; set; }
		public GameObject Icon { get; set; }
	}

	private readonly Dictionary<int, Speaker> speakers = new();
	private bool is_recording;

	public PlayerControl Player { get; set; }
	public BridgeConnection Bridge { get; set; }

	private GameClient Client => Player.Client;
	private ClientLua Lua => Player.Lua.Lua;

	protected override void OnStart()
	{
		Client.OnVoice += Hear;
		Bridge.OnDecoded += Play;
		Bridge.OnRecorded += Say;
	}

	protected override void OnDestroy()
	{
		Client.OnVoice -= Hear;
		Bridge.OnDecoded -= Play;
		Bridge.OnRecorded -= Say;

		if ( is_recording )
			Bridge.Record( false );

		foreach ( var speaker in speakers.Values )
		{
			Stop( speaker );
		}
	}

	protected override void OnUpdate()
	{
		if ( Input.Pressed( "Voice" ) && !Player.Lua.Blocks( "Voice" ) && Client.GetSetting( "sv_voiceenable", 1 ) != 0 && PlayerSettings.IsOn( PlayerSettings.HEARS_VOICE ) )
			Record( true );
		else if ( is_recording && !Input.Down( "Voice" ) )
			Record( false );

		foreach ( var (index, speaker) in speakers.Where( pair => pair.Value.LastWord > SILENCE_SECONDS && !(is_recording && pair.Key == Client.PlayerIndex) ).ToList() )
		{
			Stop( speaker );
			speakers.Remove( index );
			Lua.Voices.Remove( index );
			Tell( "PlayerEndVoice", index );
		}

		foreach ( var (index, speaker) in speakers )
		{
			var view = Player.World.FindIndex( index );

			if ( speaker.HasPlace && view is not null )
				speaker.Handle.Position = view.WorldPosition + Vector3.Up * view.Bounds.Maxs.z;

			ShowIcon( speaker, index == Client.PlayerIndex ? null : view );
		}
	}

	// keeps the sign that someone talks above their head, or hides it if they are not seen
	private void ShowIcon( Speaker speaker, EntityView view )
	{
		if ( view is null || !view.Entity.IsVisible || Lua.ConVars.Find( SHOWS_ICONS ) is { Number: 0 } )
		{
			speaker.Icon?.Destroy();
			speaker.Icon = null;
			return;
		}

		speaker.Icon ??= Sandbox.UI.VoiceIcon.Create( GameObject );
		speaker.Icon.WorldPosition = view.WorldPosition + Vector3.Up * (view.Bounds.Maxs.z + ICON_HEIGHT);
	}

	private void Record( bool is_on )
	{
		is_recording = is_on;
		Bridge.Record( is_on );

		if ( is_on )
			Find( Client.PlayerIndex, false );
	}

	// sends what the player said, and listens in to know how loud it was
	private void Say( byte[] data )
	{
		Client.SendVoice( data );
		Bridge.Decode( (byte)Client.PlayerIndex, data, RATE );
	}

	private void Hear( VoicePacket packet )
	{
		if ( packet.Data.Length == 0 || packet.Player == Client.PlayerIndex || !PlayerSettings.IsOn( PlayerSettings.HEARS_VOICE ) || Client.GetPlayer( packet.Player ) is null )
			return;

		if ( Lua.Entities.FindIndex( packet.Player ) is { } player && PlayerActionApi.IsMuted( player ) )
			return;

		Find( packet.Player, packet.HasPlace );
		Bridge.Decode( (byte)packet.Player, packet.Data, RATE );
	}

	// plays the samples of what a player said
	private void Play( byte index, byte[] bytes )
	{
		if ( bytes.Length < sizeof( short ) || !speakers.TryGetValue( index, out var speaker ) )
			return;

		var samples = new short[bytes.Length / sizeof( short )];
		Buffer.BlockCopy( bytes, 0, samples, 0, samples.Length * sizeof( short ) );
		speaker.LastWord = 0;
		Lua.Voices[index] = samples.Max( sample => MathF.Abs( sample ) ) / short.MaxValue;

		if ( index == Client.PlayerIndex )
			return;

		speaker.Handle.Volume = Lua.Entities.FindIndex( index ) is { } player ? (float)EntityApi.GetNumber( player, VOLUME, false, 1 ) : 1;
		speaker.Stream.WriteData( samples );
	}

	// returns what plays a player's voice, telling lua if they only just started
	private Speaker Find( int index, bool has_place )
	{
		if ( speakers.TryGetValue( index, out var speaker ) && speaker.HasPlace == has_place )
			return speaker;

		var is_new = speaker is null;

		if ( !is_new )
			Stop( speaker );

		var stream = new SoundStream( RATE );
		speaker = speakers[index] = new Speaker { Stream = stream, Handle = stream.Play(), HasPlace = has_place, LastWord = 0 };
		SoundView.SetReach( speaker.Handle, has_place ? LEVEL : 0 );
		SoundSettings.RouteSpeech( speaker.Handle );

		if ( is_new )
		{
			Lua.Voices[index] = 0;
			Tell( "PlayerStartVoice", index );
		}

		return speaker;
	}

	// tells lua who starts or stops talking, by number only if they are too far away to be known
	private void Tell( string hook, int index )
	{
		Lua.RunHook( hook, Lua.Entities.FindIndex( index ) ?? Lua.Entities.Null, index );
	}

	private static void Stop( Speaker speaker )
	{
		speaker.Handle.Stop();
		speaker.Stream.Dispose();
		speaker.Icon?.Destroy();
	}
}
