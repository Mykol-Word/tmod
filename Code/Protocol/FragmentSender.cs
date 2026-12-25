using System;

// sends reliable data in order, one packet's worth at a time, until the server has it all
public sealed class FragmentSender
{
	private const int SUBCHANNEL_BITS = 4;
	private const int FILE_STREAM_EMPTY = 0;

	private readonly Queue<BitWriter> waiting = new();
	private byte[] current;
	private int next_fragment;
	private int sent_sequence;
	private bool is_in_flight;
	private bool needs_send;
	private int state;

	private int Total => (current.Length + FragmentReceiver.FRAGMENT_SIZE - 1) / FragmentReceiver.FRAGMENT_SIZE;

	// true if there is something to send right now
	public bool IsDue => is_in_flight ? needs_send : current is not null || waiting.Count > 0;

	// drops everything that has not been started on
	public void Forget()
	{
		waiting.Clear();
	}

	// adds data to send after everything already queued
	public void Queue( BitWriter data )
	{
		waiting.Enqueue( data );
	}

	// takes in which fragments arrived, from the header of a server packet
	public void Acknowledge( int server_state, int acknowledged_sequence )
	{
		if ( !is_in_flight )
			return;

		if ( (server_state & 1) == state )
		{
			is_in_flight = false;
			next_fragment++;

			if ( next_fragment == Total )
				current = null;
		}
		else if ( acknowledged_sequence >= sent_sequence )
		{
			needs_send = true;
		}
	}

	// writes the next fragment if one is due, returning whether it did
	public bool Write( BitWriter writer, int sequence )
	{
		if ( !is_in_flight && !Advance() )
			return false;

		if ( !needs_send )
			return false;

		var offset = next_fragment * FragmentReceiver.FRAGMENT_SIZE;
		var length = Math.Min( FragmentReceiver.FRAGMENT_SIZE, current.Length - offset );

		writer.WriteBits( 0, SUBCHANNEL_BITS );
		writer.WriteBit( true );
		WriteHeader( writer );
		writer.WriteBytes( current.AsSpan( offset, length ).ToArray() );
		writer.WriteBits( FILE_STREAM_EMPTY, 1 );

		sent_sequence = sequence;
		needs_send = false;
		return true;
	}

	// moves on to the next fragment, returning false if there is nothing left
	private bool Advance()
	{
		if ( current is null )
		{
			if ( waiting.Count == 0 )
				return false;

			current = TakeBlock();
			next_fragment = 0;
		}

		state ^= 1;
		is_in_flight = true;
		needs_send = true;
		return true;
	}

	// returns as much of the waiting data as fits one fragment, or the first of it if that is larger
	private byte[] TakeBlock()
	{
		var block = new BitWriter();

		do
		{
			block.WriteBitsFrom( waiting.Dequeue() );
		}
		while ( waiting.TryPeek( out var next ) && block.Position + next.Position <= FragmentReceiver.FRAGMENT_SIZE * 8 );

		return block.ToArray();
	}

	// writes where this fragment belongs, and the size with the first one
	private void WriteHeader( BitWriter writer )
	{
		if ( Total == 1 )
		{
			writer.WriteBit( false );
			writer.WriteBit( false );
			writer.WriteVarInt( (uint)current.Length );
			return;
		}

		writer.WriteBit( true );
		writer.WriteBits( (uint)next_fragment, FragmentReceiver.SIZE_BITS - FragmentReceiver.FRAGMENT_BITS );
		writer.WriteBits( 1, FragmentReceiver.COUNT_BITS );

		if ( next_fragment > 0 )
			return;

		writer.WriteBit( false );
		writer.WriteBit( false );
		writer.WriteBits( (uint)current.Length, FragmentReceiver.SIZE_BITS );
	}
}
