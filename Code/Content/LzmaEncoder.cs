using System;

// packs data in the lzma format, finding repeats quickly rather than all of them
public sealed class LzmaEncoder
{
	private const int STATES = 12;
	private const int POSITIONS = 4;
	private const int LITERAL_CONTEXT_BITS = 3;
	private const int LITERAL_SIZE = 0x300;
	private const byte PROPERTIES = 0x5d;
	private const int WINDOW = 1 << 16;
	private const int PROBABILITY_BITS = 11;
	private const int MOVE_BITS = 5;
	private const uint TOP = 1 << 24;
	private const int MIN_MATCH = 3;
	private const int SHORTEST_LENGTH = 2;
	private const int MAX_MATCH = 273;
	private const int HASH_BITS = 15;
	private const int MAX_STEPS = 24;
	private const int LENGTH_STATES = 4;
	private const int SLOT_BITS = 6;
	private const int ALIGN_BITS = 4;
	private const int FIRST_MODELLED_SLOT = 4;
	private const int FIRST_DIRECT_SLOT = 14;

	private readonly List<byte> output = new();
	private readonly byte[] input;
	private readonly ushort[] is_match = MakeModel( STATES * POSITIONS );
	private readonly ushort[] is_repeat = MakeModel( STATES );
	private readonly ushort[] literals = MakeModel( LITERAL_SIZE << LITERAL_CONTEXT_BITS );
	private readonly ushort[] length_choice = MakeModel( 2 );
	private readonly ushort[] length_low = MakeModel( POSITIONS << 3 );
	private readonly ushort[] length_middle = MakeModel( POSITIONS << 3 );
	private readonly ushort[] length_high = MakeModel( 1 << 8 );
	private readonly ushort[] slots = MakeModel( LENGTH_STATES << SLOT_BITS );
	private readonly ushort[] distances = MakeModel( 1 << 7 );
	private readonly ushort[] align = MakeModel( 1 << ALIGN_BITS );

	private ulong low;
	private uint range = uint.MaxValue;
	private byte held;
	private long held_count = 1;

	private LzmaEncoder( byte[] input )
	{
		this.input = input;
	}

	// returns the data packed, starting with its settings and unpacked size
	public static byte[] Compress( byte[] input )
	{
		return new LzmaEncoder( input ).Encode();
	}

	private static ushort[] MakeModel( int size )
	{
		var model = new ushort[size];
		Array.Fill( model, (ushort)(1 << PROBABILITY_BITS - 1) );
		return model;
	}

	private byte[] Encode()
	{
		output.Add( PROPERTIES );
		output.AddRange( BitConverter.GetBytes( WINDOW ) );
		output.AddRange( BitConverter.GetBytes( (ulong)input.Length ) );

		var newest = new int[1 << HASH_BITS];
		var older = new int[input.Length];
		Array.Fill( newest, -1 );
		var state = 0;
		var last_distance = 1;
		var at = 0;

		while ( at < input.Length )
		{
			var (distance, length) = FindMatch( at, newest, older );
			var position = at & POSITIONS - 1;

			if ( length < MIN_MATCH )
			{
				WriteBit( is_match, state * POSITIONS + position, 0 );
				WriteLiteral( at, state >= 7 ? last_distance : 0 );
				state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
				length = 1;
			}
			else
			{
				WriteBit( is_match, state * POSITIONS + position, 1 );
				WriteBit( is_repeat, state, 0 );
				WriteLength( length - SHORTEST_LENGTH, position );
				WriteDistance( distance - 1, Math.Min( length - SHORTEST_LENGTH, LENGTH_STATES - 1 ) );
				state = state < 7 ? 7 : 10;
				last_distance = distance;
			}

			for ( var end = at + length; at < end; at++ )
			{
				Remember( at, newest, older );
			}
		}

		for ( var i = 0; i < 5; i++ )
		{
			ShiftLow();
		}

		return output.ToArray();
	}

	private int Hash( int at )
	{
		return (int)((uint)(input[at] | input[at + 1] << 8 | input[at + 2] << 16) * 0x9e3779b1 >> 32 - HASH_BITS);
	}

	private void Remember( int at, int[] newest, int[] older )
	{
		if ( at + MIN_MATCH > input.Length )
			return;

		var hash = Hash( at );
		older[at] = newest[hash];
		newest[hash] = at;
	}

	// returns the longest repeat among the latest places that start the same
	private (int Distance, int Length) FindMatch( int at, int[] newest, int[] older )
	{
		var best = (Distance: 0, Length: 0);

		if ( at + MIN_MATCH > input.Length )
			return best;

		var limit = Math.Min( MAX_MATCH, input.Length - at );
		var from = newest[Hash( at )];

		for ( var step = 0; step < MAX_STEPS && from >= 0 && at - from < WINDOW; step++ )
		{
			var length = 0;

			while ( length < limit && input[from + length] == input[at + length] )
			{
				length++;
			}

			if ( length > best.Length )
				best = (at - from, length);

			from = older[from];
		}

		return best;
	}

	// writes a byte, which after a repeat is told apart from the one that would have continued it
	private void WriteLiteral( int at, int distance )
	{
		var model = (at > 0 ? input[at - 1] >> 8 - LITERAL_CONTEXT_BITS : 0) * LITERAL_SIZE;
		var letter = input[at];
		var expected = distance > 0 ? input[at - distance] : 0;
		var is_expected = distance > 0;
		var symbol = 1;

		for ( var i = 7; i >= 0; i-- )
		{
			var bit = letter >> i & 1;
			var expected_bit = expected >> i & 1;
			WriteBit( literals, model + (is_expected ? (1 + expected_bit << 8) + symbol : symbol), bit );
			symbol = symbol << 1 | bit;
			is_expected &= bit == expected_bit;
		}
	}

	private void WriteLength( int length, int position )
	{
		WriteBit( length_choice, 0, length < 8 ? 0 : 1 );

		if ( length < 8 )
		{
			WriteTree( length_low, position << 3, 3, length );
			return;
		}

		WriteBit( length_choice, 1, length < 16 ? 0 : 1 );

		if ( length < 16 )
			WriteTree( length_middle, position << 3, 3, length - 8 );
		else
			WriteTree( length_high, 0, 8, length - 16 );
	}

	private void WriteDistance( int distance, int length_state )
	{
		var top = distance < FIRST_MODELLED_SLOT ? 0 : System.Numerics.BitOperations.Log2( (uint)distance );
		var slot = distance < FIRST_MODELLED_SLOT ? distance : top << 1 | distance >> top - 1 & 1;
		WriteTree( slots, length_state << SLOT_BITS, SLOT_BITS, slot );

		if ( slot < FIRST_MODELLED_SLOT )
			return;

		var bits = (slot >> 1) - 1;
		var start = (2 | slot & 1) << bits;

		if ( slot < FIRST_DIRECT_SLOT )
		{
			WriteReverseTree( distances, start - slot, bits, distance - start );
			return;
		}

		for ( var i = bits - 1; i >= ALIGN_BITS; i-- )
		{
			range >>= 1;

			if ( (distance - start >> i & 1) != 0 )
				low += range;

			Normalize();
		}

		WriteReverseTree( align, 0, ALIGN_BITS, distance - start & (1 << ALIGN_BITS) - 1 );
	}

	private void WriteTree( ushort[] model, int first, int bits, int value )
	{
		var symbol = 1;

		for ( var i = bits - 1; i >= 0; i-- )
		{
			var bit = value >> i & 1;
			WriteBit( model, first + symbol, bit );
			symbol = symbol << 1 | bit;
		}
	}

	private void WriteReverseTree( ushort[] model, int first, int bits, int value )
	{
		var symbol = 1;

		for ( var i = 0; i < bits; i++ )
		{
			var bit = value >> i & 1;
			WriteBit( model, first + symbol, bit );
			symbol = symbol << 1 | bit;
		}
	}

	private void WriteBit( ushort[] model, int index, int bit )
	{
		var bound = (range >> PROBABILITY_BITS) * model[index];

		if ( bit == 0 )
		{
			range = bound;
			model[index] += (ushort)((1 << PROBABILITY_BITS) - model[index] >> MOVE_BITS);
		}
		else
		{
			low += bound;
			range -= bound;
			model[index] -= (ushort)(model[index] >> MOVE_BITS);
		}

		Normalize();
	}

	private void Normalize()
	{
		if ( range >= TOP )
			return;

		range <<= 8;
		ShiftLow();
	}

	// moves a finished byte to the output, holding back those a carry could still change
	private void ShiftLow()
	{
		if ( low < 0xff000000 || low > uint.MaxValue )
		{
			var carry = (byte)(low >> 32);

			for ( ; held_count > 0; held_count-- )
			{
				output.Add( (byte)(held + carry) );
				held = 0xff;
			}

			held = (byte)(low >> 24);
		}

		held_count++;
		low = (low & 0x00ffffff) << 8;
	}
}
