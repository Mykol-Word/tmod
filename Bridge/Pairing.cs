using System.Security.Cryptography;
using System.Text;

namespace TerrysMod;

public sealed class Pairing
{
	private const string ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
	private const int LENGTH = 12;

	// where the bridge keeps its own files
	public static string Folder { get; } = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "terrys-mod-bridge" );

	public string Code { get; private init; }

	// returns this machine's pairing code, creating it on first run
	public static Pairing Load()
	{
		var path = Path.Combine( Folder, "pairing.txt" );

		if ( !File.Exists( path ) )
		{
			Directory.CreateDirectory( Folder );
			File.WriteAllText( path, RandomNumberGenerator.GetString( ALPHABET, LENGTH ) );
		}

		return new Pairing { Code = File.ReadAllText( path ).Trim() };
	}

	// returns true if the code is right, taking the same time either way
	public bool Matches( ReadOnlySpan<byte> code )
	{
		return CryptographicOperations.FixedTimeEquals( code, Encoding.UTF8.GetBytes( Code ) );
	}
}
