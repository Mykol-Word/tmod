using System;
using System.IO;

// reads things that happen once in the world, like shots, which the engine calls temporary entities
public static class WorldEvents
{
	private const int DELAY_BITS = 8;

	// returns the events in a message, where each holds its values the way an entity does
	public static List<Entity> Read( BitReader reader )
	{
		// a reliable event says there are none and is always alone
		var count = Math.Max( 1, (int)reader.ReadByte() );
		var body = new BitReader( reader.ReadPacked( (int)reader.ReadVarInt() ) );
		var events = new List<Entity>();

		for ( var i = 0; i < count; i++ )
		{
			if ( body.ReadBit() )
				body.Skip( DELAY_BITS );

			events.Add( ReadEvent( body, events.LastOrDefault() ) );
		}

		return events;
	}

	// returns the next event, which only holds what changed if it is of the same class as the last one
	private static Entity ReadEvent( BitReader reader, Entity last )
	{
		var type = last?.Class;

		if ( reader.ReadBit() )
		{
			// numbered from 1 here, unlike everywhere else
			type = EntityList.ReadClass( reader, 1 );
			last = null;
		}

		if ( type is null )
			throw new InvalidDataException( "event without a class" );

		var result = new Entity( 0, 0, type );

		if ( last is not null )
			result.Values = last.Values.ToArray();

		EntityList.ReadProperties( reader, result );
		return result;
	}
}
