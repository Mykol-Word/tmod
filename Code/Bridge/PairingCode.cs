using System;

// the code that lets this game use the bridge on this machine
public static class PairingCode
{
	private const string CODE_FILE = "bridge-code.txt";

	private static bool? is_saved;

	public static bool IsSaved => is_saved ??= FileSystem.Data.FileExists( CODE_FILE );

	// saves the pairing code shown in the bridge window
	[ConCmd( "gmod_pair" )]
	public static void Save( string code )
	{
		FileSystem.Data.WriteAllText( CODE_FILE, code );
		is_saved = true;
		Log.Info( "pairing code saved" );
	}

	// returns the saved code, throwing if there is none
	public static string Load()
	{
		if ( !IsSaved )
			throw new InvalidOperationException( "run gmod_pair with the code from the bridge window first" );

		return FileSystem.Data.ReadAllText( CODE_FILE );
	}
}
