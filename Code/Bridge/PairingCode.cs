using System;

// the code that lets this game use the bridge on this machine
public static class PairingCode
{
	private const string CODE_FILE = "bridge-code.txt";

	private static bool? is_saved;

	public static bool IsSaved => is_saved ??= FileSystem.Data.FileExists( CODE_FILE );

	// keeps the code the bridge gave once the player allowed it
	public static void Save( string code )
	{
		FileSystem.Data.WriteAllText( CODE_FILE, code );
		is_saved = true;
	}

	// drops a code the bridge no longer takes
	public static void Forget()
	{
		FileSystem.Data.DeleteFile( CODE_FILE );
		is_saved = false;
	}

	// returns the saved code, throwing if there is none
	public static string Load()
	{
		if ( !IsSaved )
			throw new InvalidOperationException( "the bridge is not set up yet, see the bridge page of the menu" );

		return FileSystem.Data.ReadAllText( CODE_FILE );
	}
}
