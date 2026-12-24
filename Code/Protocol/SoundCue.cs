using System;
using System.IO;
using Vector = System.Numerics.Vector3;

// one sound the server starts, changes or stops
public sealed record SoundCue
{
	private const int NEAR_ENTITY_BITS = 5;
	private const int ENTITY_BITS = 13;
	private const int NUMBER_BITS = 14;
	private const int FLAG_BITS = 12;
	private const int CHANNEL_BITS = 3;
	private const int SEQUENCE_BITS = 10;
	private const int VOLUME_BITS = 7;
	private const int LEVEL_BITS = 9;
	private const int DELAY_BITS = 13;
	private const int ORIGIN_BITS = 12;
	private const int ORIGIN_SCALE = 8;
	private const float DELAY_OFFSET = 0.1f;
	private const float LATE_DELAY_SCALE = 10f;
	private const float NORMAL_PITCH = 100f;

	public int Entity { get; init; }
	public int Number { get; init; }

	// the sound's file, for those that lua names instead of the server
	public string Path { get; init; }
	public SoundFlags Flags { get; init; }
	public int Channel { get; init; } = 6;
	public bool IsSentence { get; init; }
	public float Volume { get; init; } = 1;
	public int Level { get; init; } = 75;
	public float Pitch { get; init; } = 1;
	public float Delay { get; init; }
	public Vector Origin { get; init; }

	// returns the sounds in a message, throwing if it is malformed
	public static List<SoundCue> Read( BitReader reader )
	{
		var is_reliable = reader.ReadBit();
		var count = is_reliable ? 1 : reader.ReadByte();
		var body = new BitReader( reader.ReadPacked( (int)reader.ReadBits( is_reliable ? 8 : 16 ) ) );
		var cues = new List<SoundCue>();
		var last = new SoundCue();

		for ( var i = 0; i < count; i++ )
		{
			last = ReadNext( body, last );
			cues.Add( last );
		}

		// bodies are padded to whole bytes here
		if ( body.Remaining >= 8 )
			throw new InvalidDataException( $"{body.Remaining} bits left after {count} sounds" );

		return cues;
	}

	// returns the next sound, which only holds what differs from the last one
	private static SoundCue ReadNext( BitReader reader, SoundCue last )
	{
		var cue = last with
		{
			Entity = reader.ReadBit() ? (int)reader.ReadBits( reader.ReadBit() ? NEAR_ENTITY_BITS : ENTITY_BITS ) : last.Entity,
			Number = ReadChange( reader, NUMBER_BITS, last.Number ),
			Flags = (SoundFlags)ReadChange( reader, FLAG_BITS, (int)last.Flags ),
			Channel = ReadChange( reader, CHANNEL_BITS, last.Channel )
		};

		reader.ReadBit();
		cue = cue with { IsSentence = reader.ReadBit() };

		if ( cue.Flags == SoundFlags.Stop )
			return cue with { Volume = 0, Level = 0, Pitch = 1, Delay = 0, Origin = Vector.Zero };

		// the number that orders sounds: the same, one more, or sent whole
		if ( !reader.ReadBit() && !reader.ReadBit() )
			reader.Skip( SEQUENCE_BITS );

		cue = cue with
		{
			Volume = reader.ReadBit() ? reader.ReadBits( VOLUME_BITS ) / 127f : last.Volume,
			Level = ReadChange( reader, LEVEL_BITS, last.Level ),
			Pitch = reader.ReadBit() ? reader.ReadByte() / NORMAL_PITCH : last.Pitch
		};

		// a room effect, which s&box works out itself
		if ( reader.ReadBit() )
			reader.ReadByte();

		cue = cue with
		{
			Delay = reader.ReadBit() ? ReadDelay( reader ) : last.Delay,
			Origin = new Vector( ReadAxis( reader, last.Origin.X ), ReadAxis( reader, last.Origin.Y ), ReadAxis( reader, last.Origin.Z ) )
		};

		if ( reader.ReadBit() )
			reader.Skip( ENTITY_BITS + 1 );

		return cue;
	}

	// returns a number, or the last one if it has not changed
	private static int ReadChange( BitReader reader, int bits, int last )
	{
		return reader.ReadBit() ? (int)reader.ReadBits( bits ) : last;
	}

	// returns one part of a position, or the last one if it has not changed
	private static float ReadAxis( BitReader reader, float last )
	{
		return reader.ReadBit() ? reader.ReadSignedBits( ORIGIN_BITS ) * ORIGIN_SCALE : last;
	}

	// returns seconds until a sound starts, or below zero for one that already has
	private static float ReadDelay( BitReader reader )
	{
		var delay = reader.ReadSignedBits( DELAY_BITS ) / 1000f;
		return (delay < 0 ? delay * LATE_DELAY_SCALE : delay) - DELAY_OFFSET;
	}
}
