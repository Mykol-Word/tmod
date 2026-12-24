using System;
using System.IO;

// understands the lua messages of gmod's own gamemode, until its lua can run
public sealed class GameEvents
{
	private const string SUICIDE = "suicide";
	private const int TYPE_BITS = 2;
	private const int ENTITY_BITS = 13;
	private const int TYPE_TEXT = 1;
	private const int TYPE_ENTITY = 2;

	private readonly GameClient client;
	private readonly HashSet<string> logged = new();

	// raised with each death everyone is told about
	public event Action<DeathNotice> OnDeath;

	// raised with the text of each notice
	public event Action<string> OnNotice;

	public GameEvents( GameClient client )
	{
		this.client = client;
		client.OnNetMessage += Read;
		client.OnLuaCommand += lua => LogOnce( $"lua from the server not supported: {lua}" );
	}

	// handles one lua message, ignoring it if a server uses the name for something else
	private void Read( ushort id, BitReader reader )
	{
		var name = client.GetNetworkString( id );

		try
		{
			switch ( name )
			{
				case "DeathNoticeEvent":
					ReadDeath( reader );
					break;
				case "Undo_FireUndo":
					ReadUndo( reader );
					break;
				default:
					LogOnce( $"lua message not supported: {name}" );
					break;
			}
		}
		catch ( InvalidDataException error )
		{
			LogOnce( $"lua message {name} is malformed: {error.Message}" );
		}
	}

	// takes in who killed whom, and with what
	private void ReadDeath( BitReader reader )
	{
		var (attacker, attacker_index) = ReadName( reader );
		var inflictor = reader.ReadString();
		var (victim, victim_index) = ReadName( reader );

		OnDeath?.Invoke( new DeathNotice( inflictor == SUICIDE ? "" : attacker, inflictor, victim )
		{
			IsAttackerNpc = client.GetPlayer( attacker_index ) is null,
			IsVictimNpc = client.GetPlayer( victim_index ) is null,
			IsMine = attacker_index == client.PlayerIndex
		} );
	}

	// takes in what the player undid
	private void ReadUndo( BitReader reader )
	{
		var name = reader.ReadString();
		OnNotice?.Invoke( reader.ReadBit() ? reader.ReadString() : $"Undone {GetTitle( name )}" );
	}

	// returns a name sent as text or as an entity, and the entity's index or 0
	private (string Name, int Index) ReadName( BitReader reader )
	{
		var type = reader.ReadBits( TYPE_BITS );

		if ( type == TYPE_TEXT )
			return (GetTitle( reader.ReadString() ), 0);

		if ( type != TYPE_ENTITY )
			return ("", 0);

		var index = (int)reader.ReadBits( ENTITY_BITS );
		var entity = client.Entities.Find( index );
		return (client.GetPlayer( index )?.Name ?? (entity is null ? "" : GetTitle( $"#{client.GetClassName( entity )}" )), index);
	}

	// returns a name fit to read, from one that may be a # and a class
	private static string GetTitle( string name )
	{
		if ( !name.StartsWith( '#' ) )
			return name;

		// names in gmod's language files are grouped with dots, and classes start with what kind they are
		var last = name[(name.LastIndexOf( '.' ) + 1)..];
		return last[(last.IndexOf( '_' ) + 1)..].TrimStart( '#' ).Replace( '_', ' ' );
	}

	// logs something the first time it comes up
	private void LogOnce( string text )
	{
		if ( logged.Add( text ) )
			Log.Info( text );
	}
}
