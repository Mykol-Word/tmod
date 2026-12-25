using System;
using System.IO;

// a part of an image, from 0 to 1
public readonly record struct SheetArea( float Left, float Top, float Right, float Bottom )
{
	public static readonly SheetArea ALL = new( 0, 0, 1, 1 );
}

// the animations that are laid out next to each other in one image
public sealed class SpriteSheet
{
	private const int MAX_SEQUENCES = 1024;
	private const int AREA_SIZE = 16;
	private const int AREAS = 4;

	private sealed record Sequence( bool StopsAtEnd, float Seconds, List<(float Start, SheetArea Area)> Frames );

	private readonly Dictionary<int, Sequence> sequences = new();

	// reads the list of animations a texture carries, throwing if it is malformed
	public SpriteSheet( byte[] contents )
	{
		var file = new ByteView( contents );
		var areas = file.Int( 0 ) == 0 ? 1 : AREAS;
		var count = Math.Min( file.Count( 4, AREA_SIZE ), MAX_SEQUENCES );
		var at = 8;

		for ( var i = 0; i < count; i++ )
		{
			var (number, stops) = (file.Int( at ), file.Int( at + 4 ) != 0);
			var length = file.Count( at + 8, 4 + areas * AREA_SIZE );
			var frames = new List<(float, SheetArea)>( length );
			var seconds = 0f;
			at += AREA_SIZE;

			for ( var j = 0; j < length; j++ )
			{
				frames.Add( (seconds, new SheetArea( file.Float( at + 4 ), file.Float( at + 8 ), file.Float( at + 12 ), file.Float( at + 16 ) )) );
				seconds += Math.Max( 0, file.Float( at ) );
				at += 4 + areas * AREA_SIZE;
			}

			if ( length > 0 )
				sequences[number] = new Sequence( stops, seconds, frames );
		}
	}

	// returns how many frames an animation has, or 1 if there is no such animation
	public int GetLength( int number )
	{
		return Find( number )?.Frames.Count ?? 1;
	}

	// returns the frame shown at a time where 1 is once through, with the next one and how far it has blended into that
	public (SheetArea Now, SheetArea Next, float Blend) Get( int number, float cycle )
	{
		if ( Find( number ) is not { } sequence )
			return (SheetArea.ALL, SheetArea.ALL, 0);

		var frames = sequence.Frames;
		var time = (sequence.StopsAtEnd ? Math.Clamp( cycle, 0, 1 ) : cycle - MathF.Floor( cycle )) * sequence.Seconds;
		var index = Math.Max( 0, frames.FindLastIndex( frame => frame.Start <= time ) );
		var next = index + 1 < frames.Count ? index + 1 : sequence.StopsAtEnd ? index : 0;
		var end = index + 1 < frames.Count ? frames[index + 1].Start : sequence.Seconds;
		var length = end - frames[index].Start;
		return (frames[index].Area, frames[next].Area, length <= 0 ? 0 : Math.Clamp( (time - frames[index].Start) / length, 0, 1 ));
	}

	private Sequence Find( int number )
	{
		return sequences.GetValueOrDefault( number ) ?? (sequences.Count == 0 ? null : sequences.GetValueOrDefault( Math.Abs( number ) % sequences.Count ));
	}
}
