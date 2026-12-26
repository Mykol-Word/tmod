using System;
using System.IO;

// decodes the lzma alone format, used by gmod for lua files and by valve for map lumps
public sealed class Lzma
{
	private const int HEADER_BYTES = 13;
	private const long MAX_SIZE = 256 * 1024 * 1024;
	private const int PROBABILITY_BITS = 11;
	private const ushort HALF = 1 << PROBABILITY_BITS - 1;
	private const int ADAPT_SHIFT = 5;
	private const uint TOP = 1 << 24;
	private const int STATES = 12;
	private const int POSITION_STATES = 16;
	private const int LENGTH_CONTEXTS = 4;
	private const int ALIGN_BITS = 4;
	private const int FIRST_MODEL_SLOT = 4;
	private const int END_MODEL_SLOT = 14;
	private const int MIN_MATCH = 2;

	private sealed class LengthDecoder
	{
		private readonly ushort[] choice = NewProbabilities( 2 );
		private readonly ushort[] low = NewProbabilities( POSITION_STATES << 3 );
		private readonly ushort[] middle = NewProbabilities( POSITION_STATES << 3 );
		private readonly ushort[] high = NewProbabilities( 1 << 8 );

		// returns the next match length, before the minimum is added
		public int Decode( Lzma lzma, int position_state )
		{
			if ( lzma.DecodeBit( choice, 0 ) == 0 )
				return lzma.DecodeTree( low, position_state << 3, 3 );

			if ( lzma.DecodeBit( choice, 1 ) == 0 )
				return 8 + lzma.DecodeTree( middle, position_state << 3, 3 );

			return 16 + lzma.DecodeTree( high, 0, 8 );
		}
	}

	private readonly byte[] input;
	private int read = HEADER_BYTES;
	private uint range = uint.MaxValue;
	private uint code;

	private readonly int literal_context_bits;
	private readonly int literal_position_mask;
	private readonly int position_mask;

	private readonly ushort[] literals;
	private readonly ushort[] is_match = NewProbabilities( STATES * POSITION_STATES );
	private readonly ushort[] is_repeat = NewProbabilities( STATES );
	private readonly ushort[] is_repeat_0 = NewProbabilities( STATES );
	private readonly ushort[] is_repeat_1 = NewProbabilities( STATES );
	private readonly ushort[] is_repeat_2 = NewProbabilities( STATES );
	private readonly ushort[] is_long_repeat_0 = NewProbabilities( STATES * POSITION_STATES );
	private readonly ushort[] slots = NewProbabilities( LENGTH_CONTEXTS << 6 );
	private readonly ushort[] distances = NewProbabilities( 1 + (1 << END_MODEL_SLOT / 2) - END_MODEL_SLOT );
	private readonly ushort[] align = NewProbabilities( 1 << ALIGN_BITS );
	private readonly LengthDecoder match_length = new();
	private readonly LengthDecoder repeat_length = new();

	private Lzma( byte[] input )
	{
		this.input = input;
		int properties = input[0];

		if ( properties >= 9 * 5 * 5 )
			throw new InvalidDataException( "bad lzma properties" );

		literal_context_bits = properties % 9;
		literal_position_mask = (1 << properties / 9 % 5) - 1;
		position_mask = (1 << properties / 45) - 1;
		literals = NewProbabilities( 0x300 << literal_context_bits + properties / 9 % 5 );

		read++;

		for ( var i = 0; i < 4; i++ )
		{
			code = code << 8 | NextByte();
		}
	}

	// returns the original data, throwing if it is malformed or too large
	public static byte[] Decompress( byte[] input, long most = MAX_SIZE )
	{
		if ( input.Length < HEADER_BYTES + 5 )
			throw new InvalidDataException( "lzma data too short" );

		var size = BitConverter.ToInt64( input, 5 );

		if ( size > most )
			throw new InvalidDataException( $"lzma data claims {size} bytes" );

		return new Lzma( input ).Decode( size );
	}

	// returns all output, up to the given size or an end marker when it is negative
	private byte[] Decode( long size )
	{
		var output = new List<byte>( size > 0 ? (int)Math.Min( size, 1 << 20 ) : 0 );
		var state = 0;
		int distance_0 = 0, distance_1 = 0, distance_2 = 0, distance_3 = 0;

		while ( size < 0 || output.Count < size )
		{
			var position_state = output.Count & position_mask;
			var context = state * POSITION_STATES + position_state;

			if ( DecodeBit( is_match, context ) == 0 )
			{
				output.Add( DecodeLiteral( output, state, distance_0 ) );
				state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
				continue;
			}

			int length;

			if ( DecodeBit( is_repeat, state ) == 0 )
			{
				(distance_3, distance_2, distance_1) = (distance_2, distance_1, distance_0);
				length = match_length.Decode( this, position_state );
				state = state < 7 ? 7 : 10;
				distance_0 = DecodeDistance( length );

				if ( distance_0 == -1 )
					break;
			}
			else
			{
				if ( DecodeBit( is_repeat_0, state ) == 0 )
				{
					if ( DecodeBit( is_long_repeat_0, context ) == 0 )
					{
						state = state < 7 ? 9 : 11;
						Copy( output, distance_0, 1, size );
						continue;
					}
				}
				else if ( DecodeBit( is_repeat_1, state ) == 0 )
				{
					(distance_0, distance_1) = (distance_1, distance_0);
				}
				else if ( DecodeBit( is_repeat_2, state ) == 0 )
				{
					(distance_0, distance_1, distance_2) = (distance_2, distance_0, distance_1);
				}
				else
				{
					(distance_0, distance_1, distance_2, distance_3) = (distance_3, distance_0, distance_1, distance_2);
				}

				length = repeat_length.Decode( this, position_state );
				state = state < 7 ? 8 : 11;
			}

			Copy( output, distance_0, length + MIN_MATCH, size );
		}

		return output.ToArray();
	}

	// repeats earlier output, stopping at the final size
	private static void Copy( List<byte> output, int distance, int length, long size )
	{
		var source = output.Count - distance - 1;

		if ( source < 0 || output.Count + (long)length > (size < 0 ? MAX_SIZE : size) )
			throw new InvalidDataException( "bad lzma match" );

		for ( var i = 0; i < length; i++ )
		{
			output.Add( output[source + i] );
		}
	}

	// returns the next plain byte, predicted from the one before and the last match
	private byte DecodeLiteral( List<byte> output, int state, int distance )
	{
		var previous = output.Count > 0 ? output[^1] : 0;
		var context = ((output.Count & literal_position_mask) << literal_context_bits) + (previous >> 8 - literal_context_bits);
		var offset = 0x300 * context;
		var symbol = 1;

		if ( state >= 7 )
		{
			int match = output[output.Count - distance - 1];

			while ( symbol < 0x100 )
			{
				var match_bit = match >> 7 & 1;
				match <<= 1;
				var bit = DecodeBit( literals, offset + (1 + match_bit << 8) + symbol );
				symbol = symbol << 1 | bit;

				if ( match_bit != bit )
					break;
			}
		}

		while ( symbol < 0x100 )
		{
			symbol = symbol << 1 | DecodeBit( literals, offset + symbol );
		}

		return (byte)symbol;
	}

	// returns how far back a match starts, or -1 for the end marker
	private int DecodeDistance( int length )
	{
		var slot = DecodeTree( slots, Math.Min( length, LENGTH_CONTEXTS - 1 ) << 6, 6 );

		if ( slot < FIRST_MODEL_SLOT )
			return slot;

		var direct_bits = (slot >> 1) - 1;
		var distance = (uint)(2 | slot & 1) << direct_bits;

		if ( slot < END_MODEL_SLOT )
			return (int)distance + DecodeReverseTree( distances, (int)distance - slot, direct_bits );

		distance += DecodeDirect( direct_bits - ALIGN_BITS ) << ALIGN_BITS;
		return (int)(distance + (uint)DecodeReverseTree( align, 0, ALIGN_BITS ));
	}

	// returns a number stored most significant bit first
	private int DecodeTree( ushort[] probabilities, int offset, int bits )
	{
		var symbol = 1;

		for ( var i = 0; i < bits; i++ )
		{
			symbol = symbol << 1 | DecodeBit( probabilities, offset + symbol );
		}

		return symbol - (1 << bits);
	}

	// returns a number stored least significant bit first
	private int DecodeReverseTree( ushort[] probabilities, int offset, int bits )
	{
		var node = 1;
		var symbol = 0;

		for ( var i = 0; i < bits; i++ )
		{
			var bit = DecodeBit( probabilities, offset + node );
			node = node << 1 | bit;
			symbol |= bit << i;
		}

		return symbol;
	}

	// returns bits that were stored without prediction
	private uint DecodeDirect( int bits )
	{
		uint value = 0;

		for ( var i = 0; i < bits; i++ )
		{
			range >>= 1;
			var bit = code >= range ? 1u : 0u;
			code -= range * bit;
			value = value << 1 | bit;
			Normalize();
		}

		return value;
	}

	// returns one predicted bit and adapts its probability
	private int DecodeBit( ushort[] probabilities, int index )
	{
		uint probability = probabilities[index];
		var bound = (range >> PROBABILITY_BITS) * probability;
		int bit;

		if ( code < bound )
		{
			range = bound;
			probabilities[index] = (ushort)(probability + ((1 << PROBABILITY_BITS) - probability >> ADAPT_SHIFT));
			bit = 0;
		}
		else
		{
			range -= bound;
			code -= bound;
			probabilities[index] = (ushort)(probability - (probability >> ADAPT_SHIFT));
			bit = 1;
		}

		Normalize();
		return bit;
	}

	// refills the range once its top byte is used up
	private void Normalize()
	{
		if ( range >= TOP )
			return;

		range <<= 8;
		code = code << 8 | NextByte();
	}

	// returns the next input byte, throwing past the end
	private byte NextByte()
	{
		return read < input.Length ? input[read++] : throw new InvalidDataException( "lzma data ends early" );
	}

	// returns probabilities that all start even
	private static ushort[] NewProbabilities( int count )
	{
		var probabilities = new ushort[count];
		Array.Fill( probabilities, HALF );
		return probabilities;
	}
}
