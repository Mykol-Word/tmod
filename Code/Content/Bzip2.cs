using System;
using System.IO;

// decodes bzip2, which servers pack their web downloads with
public sealed class Bzip2
{
	private const int BLOCK_UNIT = 100000;
	private const ulong BLOCK_MAGIC = 0x314159265359;
	private const ulong END_MAGIC = 0x177245385090;
	private const int GROUP_SIZE = 50;
	private const int MAX_LENGTH = 20;
	private const int MAX_SYMBOLS = 258;
	private const int MAX_SELECTORS = 32768;
	private const int RUN_BEFORE_COUNT = 4;

	// a set of codes, where shorter codes are numerically first
	private sealed class Codes
	{
		private readonly int[] limits = new int[MAX_LENGTH + 2];
		private readonly int[] offsets = new int[MAX_LENGTH + 2];
		private readonly int[] symbols;

		public Codes( int[] lengths )
		{
			symbols = Enumerable.Range( 0, lengths.Length ).OrderBy( symbol => lengths[symbol] ).ToArray();
			var code = 0;
			var used = 0;

			for ( var length = 1; length <= MAX_LENGTH; length++ )
			{
				var count = lengths.Count( other => other == length );
				offsets[length] = used - code;
				code += count;
				used += count;
				limits[length] = code;
				code <<= 1;
			}
		}

		// reads one symbol
		public int Read( Bzip2 source )
		{
			var code = 0;

			for ( var length = 1; length <= MAX_LENGTH; length++ )
			{
				code = code << 1 | source.ReadBits( 1 );

				if ( code < limits[length] && code + offsets[length] >= 0 )
					return symbols[code + offsets[length]];
			}

			throw new InvalidDataException( "unknown bzip2 code" );
		}
	}

	private readonly byte[] input;
	private readonly int max_size;
	private readonly MemoryStream output = new();
	private int read;
	private uint held;
	private int held_bits;

	private Bzip2( byte[] input, int max_size )
	{
		this.input = input;
		this.max_size = max_size;
	}

	// returns the unpacked data, throwing if it is malformed or larger than allowed
	public static byte[] Decompress( byte[] input, int max_size )
	{
		var source = new Bzip2( input, max_size );

		do
		{
			source.ReadStream();
		}
		while ( source.read < input.Length );

		return source.output.ToArray();
	}

	// unpacks one stream, of which a file can have several
	private void ReadStream()
	{
		var signature = ReadBits( 24 );
		var size = ReadBits( 8 ) - '0';

		if ( signature != ('B' << 16 | 'Z' << 8 | 'h') || size is < 1 or > 9 )
			throw new InvalidDataException( "not bzip2" );

		while ( true )
		{
			var magic = (ulong)ReadBits( 24 ) << 24 | (uint)ReadBits( 24 );
			ReadBits( 16 );
			ReadBits( 16 );

			if ( magic == END_MAGIC )
				break;

			if ( magic != BLOCK_MAGIC )
				throw new InvalidDataException( "bzip2 block is damaged" );

			ReadBlock( size * BLOCK_UNIT );
		}

		held_bits = 0;
	}

	private void ReadBlock( int block_size )
	{
		if ( ReadBits( 1 ) != 0 )
			throw new InvalidDataException( "old bzip2 files are not supported" );

		var origin = ReadBits( 24 );
		var bytes = ReadUsedBytes();
		var (tables, selectors) = ReadTables( bytes.Count + 2 );
		var block = new byte[block_size];
		var length = ReadMoved( block, bytes, tables, selectors );

		if ( origin >= length )
			throw new InvalidDataException( "bzip2 block is damaged" );

		Unsort( block, length, origin );
	}

	// returns which byte values the block has
	private List<byte> ReadUsedBytes()
	{
		var groups = ReadBits( 16 );
		var bytes = new List<byte>();

		for ( var group = 0; group < 16; group++ )
		{
			if ( (groups >> 15 - group & 1) == 0 )
				continue;

			var used = ReadBits( 16 );

			for ( var i = 0; i < 16; i++ )
			{
				if ( (used >> 15 - i & 1) != 0 )
					bytes.Add( (byte)(group * 16 + i) );
			}
		}

		return bytes;
	}

	// returns the block's code sets and which of them each group of symbols uses
	private (Codes[] Tables, int[] Selectors) ReadTables( int symbols )
	{
		var count = ReadBits( 3 );
		var selectors = new int[ReadBits( 15 )];

		if ( count is < 2 or > 6 || selectors.Length is 0 or > MAX_SELECTORS || symbols > MAX_SYMBOLS )
			throw new InvalidDataException( "bzip2 block is damaged" );

		var recent = Enumerable.Range( 0, count ).ToList();

		for ( var i = 0; i < selectors.Length; i++ )
		{
			var place = 0;

			while ( ReadBits( 1 ) != 0 )
			{
				if ( ++place >= count )
					throw new InvalidDataException( "bzip2 block is damaged" );
			}

			selectors[i] = recent[place];
			recent.RemoveAt( place );
			recent.Insert( 0, selectors[i] );
		}

		return (Enumerable.Range( 0, count ).Select( _ => ReadCodes( symbols ) ).ToArray(), selectors);
	}

	private Codes ReadCodes( int symbols )
	{
		var lengths = new int[symbols];
		var length = ReadBits( 5 );

		for ( var i = 0; i < symbols; i++ )
		{
			while ( true )
			{
				if ( length is < 1 or > MAX_LENGTH )
					throw new InvalidDataException( "bzip2 block is damaged" );

				if ( ReadBits( 1 ) == 0 )
					break;

				length += ReadBits( 1 ) == 0 ? 1 : -1;
			}

			lengths[i] = length;
		}

		return new Codes( lengths );
	}

	// fills the block, whose bytes are given by how recently they were used, and returns its length
	private int ReadMoved( byte[] block, List<byte> recent, Codes[] tables, int[] selectors )
	{
		var end = recent.Count + 1;
		var length = 0;
		var run = 0;
		var run_step = 1;

		for ( var i = 0; ; i++ )
		{
			if ( i / GROUP_SIZE >= selectors.Length )
				throw new InvalidDataException( "bzip2 block has no end" );

			var symbol = tables[selectors[i / GROUP_SIZE]].Read( this );

			// the first two symbols are digits of how often the last byte repeats
			if ( symbol < 2 && run_step <= block.Length )
			{
				run += run_step << symbol;
				run_step <<= 1;
				continue;
			}

			if ( run > block.Length - length || run > 0 && recent.Count == 0 )
				throw new InvalidDataException( "bzip2 block is too long" );

			if ( run > 0 )
				block.AsSpan( length, run ).Fill( recent[0] );

			length += run;
			run = 0;
			run_step = 1;

			if ( symbol == end )
				return length;

			if ( symbol < 2 || length == block.Length )
				throw new InvalidDataException( "bzip2 block is too long" );

			var value = recent[symbol - 1];
			recent.RemoveAt( symbol - 1 );
			recent.Insert( 0, value );
			block[length++] = value;
		}
	}

	// writes out a block that was sorted to pack better
	private void Unsort( byte[] block, int length, int origin )
	{
		var starts = new int[257];

		for ( var i = 0; i < length; i++ )
		{
			starts[block[i] + 1]++;
		}

		for ( var i = 1; i < starts.Length; i++ )
		{
			starts[i] += starts[i - 1];
		}

		var next = new int[length];

		for ( var i = 0; i < length; i++ )
		{
			next[starts[block[i]]++] = i;
		}

		var last = -1;
		var repeats = 0;
		var at = next[origin];

		for ( var i = 0; i < length; i++, at = next[at] )
		{
			var value = block[at];

			// after four equal bytes comes a count of how many more there are
			if ( repeats == RUN_BEFORE_COUNT )
			{
				Write( (byte)last, value );
				repeats = 0;
				last = -1;
				continue;
			}

			repeats = value == last ? repeats + 1 : 1;
			last = value;
			Write( value, 1 );
		}
	}

	private void Write( byte value, int count )
	{
		if ( output.Length + count > max_size )
			throw new InvalidDataException( "bzip2 file is too large" );

		for ( var i = 0; i < count; i++ )
		{
			output.WriteByte( value );
		}
	}

	// returns the next bits, highest first
	private int ReadBits( int count )
	{
		while ( held_bits < count )
		{
			if ( read >= input.Length )
				throw new InvalidDataException( "bzip2 file is cut off" );

			held = held << 8 | input[read++];
			held_bits += 8;
		}

		held_bits -= count;
		return (int)(held >> held_bits & (1u << count) - 1);
	}
}
