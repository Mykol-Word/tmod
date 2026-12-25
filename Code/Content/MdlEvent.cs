// something that happens at a point from 0 to 1 in an animation, by its number or for newer ones its name
public sealed record MdlEvent( float Cycle, int Number, string Name, string Options )
{
	private const int SIZE = 80;
	private const int OPTIONS_SIZE = 64;
	private const int MAX_EVENTS = 1024;
	private const int FIRST_CLIENT = 5000;
	private const int HAS_NAME = 1 << 10;

	// the newer ones that are not only for the server, with the numbers scripts know them by
	private static readonly Dictionary<string, int> NAMES = new()
	{
		["AE_CL_PLAYSOUND"] = 15,
		["AE_CL_STOPSOUND"] = 17,
		["AE_CLIENT_EFFECT_ATTACH"] = 20,
		["AE_MUZZLEFLASH"] = 21,
		["AE_NPC_MUZZLEFLASH"] = 22,
		["AE_CL_CREATE_PARTICLE_EFFECT"] = 32,
		["AE_CL_ENABLE_BODYGROUP"] = 34,
		["AE_CL_DISABLE_BODYGROUP"] = 35,
		["AE_CL_BODYGROUP_SET_VALUE"] = 36
	};

	// returns the events of the animation described at a place in a model that are not only for the server
	public static List<MdlEvent> ReadAll( ByteView file, int sequence )
	{
		var events = new List<MdlEvent>();
		var count = int.Clamp( file.Int( sequence + 24 ), 0, MAX_EVENTS );

		for ( var i = 0; i < count; i++ )
		{
			var at = sequence + file.Int( sequence + 28 ) + i * SIZE;
			var number = file.Int( at + 4 );
			var name = (file.Int( at + 8 ) & HAS_NAME) != 0 ? file.Text( at + file.Int( at + 76 ) ) : "";

			if ( name.Length > 0 && !NAMES.TryGetValue( name, out number ) || name.Length == 0 && number < FIRST_CLIENT )
				continue;

			events.Add( new MdlEvent( file.Float( at ), number, name, ReadOptions( file, at + 12 ) ) );
		}

		return events;
	}

	private static string ReadOptions( ByteView file, int at )
	{
		var text = file.Text( at );
		return text.Length > OPTIONS_SIZE ? text[..OPTIONS_SIZE] : text;
	}
}
