using System;
using System.Threading.Tasks;

// shows what is said and heard as text while the player has captions on
public sealed class Captions : Component
{
	public const string SHOWS = "closecaption";
	public const string SPEECH_ONLY = "cc_subtitles";
	private const string FILE = "garrysmod/resource/closecaption_english.dat";
	private const float LINGER = 1;
	private const float FADE = 0.5f;
	private const int MAX_LINES = 5;

	// a caption that is on screen, and when it goes
	public sealed record Line( Caption Caption, float End )
	{
		public float Opacity => ((End - RealTime.Now) / FADE).Clamp( 0, 1 );
	}

	private readonly List<Line> lines = new();
	private readonly Dictionary<string, float> rests = new();
	private Task<CaptionFile> file;

	public WorldView World { get; set; }

	public IReadOnlyList<Line> Lines => lines;

	protected override void OnStart()
	{
		World.Client.OnCaption += Show;
	}

	protected override void OnDestroy()
	{
		World.Client.OnCaption -= Show;
	}

	protected override void OnUpdate()
	{
		lines.RemoveAll( line => line.End <= RealTime.Now );
	}

	// shows the caption a sound has, if the installed gmod has one
	public async void Show( string sound, float seconds )
	{
		if ( !PlayerSettings.IsOn( SHOWS ) )
			return;

		file ??= Load();

		if ( (await file)?.Find( sound ) is { } written && IsValid )
			Add( sound, written, seconds );
	}

	// shows a text for some seconds, leaving out what is not said if the player wants that
	public void Add( string name, string written, float seconds )
	{
		var caption = Caption.Read( written );

		if ( !PlayerSettings.IsOn( SHOWS ) || caption.Text.Length == 0 || caption.IsEffect && PlayerSettings.IsOn( SPEECH_ONLY ) || rests.GetValueOrDefault( name ) > RealTime.Now )
			return;

		rests[name] = RealTime.Now + caption.Rest;
		lines.Add( new Line( caption, RealTime.Now + seconds + LINGER ) );

		if ( lines.Count > MAX_LINES )
			lines.RemoveAt( 0 );
	}

	private static async Task<CaptionFile> Load()
	{
		try
		{
			return PlayerSettings.UsesInstalledGmod && InstalledGmod.IsInstalled ? new CaptionFile( await InstalledPackages.ReadLoose( FILE ) ) : null;
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not read the captions of the installed gmod: {error.Message}" );
			return null;
		}
	}
}
