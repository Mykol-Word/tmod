using System;

// turns the player's input into one command per server tick and packs them for sending
public sealed class CommandSender
{
	private const int NEW_BITS = 4;
	private const int BACKUP_BITS = 3;
	private const int MAX_NEW = 8;
	private const int BACKUPS = 3;
	private const double MAX_AHEAD = 0.5;

	private readonly List<UserCommand> recent = new();
	private double next_time;
	private int unsent;

	// the number of the last command made
	public int LastNumber => recent.LastOrDefault().Number;

	// true if there are commands the server was not sent yet
	public bool HasNew => unsent > 0;

	// what is held right now, where a weapon, impulse or wheel turn only counts once
	public UserCommand Input { get; set; }

	// changes each command before it is sent, if set
	public Func<UserCommand, UserCommand> Change { get; set; }

	// raised with each command as it is made, in order
	public event Action<UserCommand> OnCommand;

	// returns how much of the time from the last command to the next has passed, which can be a little more or less than all of it
	public float GetProgress( double now, float interval )
	{
		return (float)Math.Clamp( 1 - (next_time - now) / interval, -MAX_AHEAD, 1 + MAX_AHEAD );
	}

	// starts over for a new map, whose ticks start over too
	public void Reset()
	{
		recent.Clear();
		unsent = 0;
	}

	// makes the commands that are due by now
	public void Update( double now, float interval, int server_tick )
	{
		// after a pause the missed time is dropped rather than caught up on
		if ( next_time < now - MAX_NEW * interval )
			next_time = now;

		while ( next_time <= now && unsent < MAX_NEW )
		{
			next_time += interval;
			unsent++;

			var last = recent.LastOrDefault();
			var command = Input with { Number = last.Number + 1, Tick = Math.Max( last.Tick + 1, server_tick ) };
			Input = Input with { Weapon = 0, Impulse = 0, Wheel = 0, MouseX = 0, MouseY = 0 };
			command = Change?.Invoke( command ) ?? command;
			recent.Add( command );
			OnCommand?.Invoke( command );
		}

		if ( recent.Count > MAX_NEW + BACKUPS )
			recent.RemoveRange( 0, recent.Count - MAX_NEW - BACKUPS );
	}

	// appends the new commands, repeating a few old ones in case their packet was lost
	public void Write( BitWriter writer )
	{
		var backups = Math.Min( BACKUPS, recent.Count - unsent );
		var body = new BitWriter();
		var last = new UserCommand();

		foreach ( var command in recent.Skip( recent.Count - unsent - backups ) )
		{
			command.Write( body, last );
			last = command;
		}

		writer.WriteBits( (uint)unsent, NEW_BITS );
		writer.WriteBits( (uint)backups, BACKUP_BITS );
		writer.WriteUShort( (ushort)body.Position );
		writer.WriteBitsFrom( body );
		unsent = 0;
	}
}
