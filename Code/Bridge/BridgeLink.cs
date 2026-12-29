using System;
using System.Threading.Tasks;

public enum BridgeState
{
	// not looked for yet
	Unknown,

	// not running, or not downloaded
	Missing,

	// running, but the player has not allowed this game yet
	Unpaired,

	// asking the player in the bridge's window
	Asking,

	// from before what this game needs
	Outdated,

	Ready
}

// whether the bridge can be used, which the menu follows while it is shown
public static class BridgeLink
{
	private const float CHECK_SECONDS = 1.5f;

	// a check that was cut off, as by the scene ending, is given up after this
	private const float LOST_SECONDS = 10f;
	private const string WRONG_CODE = "wrong pairing code";

	private static BridgeConnection connection;
	private static bool is_checking;
	private static RealTimeSince since_check = CHECK_SECONDS;

	public static BridgeState State { get; private set; }

	public static bool IsReady => State == BridgeState.Ready;

	// why the player was not let in after asking, or nothing
	public static string Problem { get; private set; } = "";

	// looks for the bridge every now and then, and notices when it is closed
	public static void Update()
	{
		if ( connection is { IsConnected: false } )
			Drop();

		if ( connection is not null || since_check < (is_checking ? LOST_SECONDS : CHECK_SECONDS) )
			return;

		_ = Check();
	}

	// asks the player in the bridge's window to allow this game
	public static async Task Ask()
	{
		if ( State != BridgeState.Unpaired )
			return;

		State = BridgeState.Asking;
		Problem = "";
		var asked = connection;

		try
		{
			PairingCode.Save( await asked.AskForCode() );
			await Pair( asked );
		}
		catch ( Exception error )
		{
			Problem = error.Message;
			asked.Dispose();
			Drop();
		}
	}

	// connects to the bridge and finds out whether it lets this game in
	private static async Task Check()
	{
		is_checking = true;
		since_check = 0;
		var found = new BridgeConnection();

		try
		{
			await found.ConnectSocket();

			if ( PairingCode.IsSaved )
				await Pair( found );
			else
				State = BridgeState.Unpaired;

			connection = found;
		}
		catch ( Exception error )
		{
			found.Dispose();

			if ( error.Message == WRONG_CODE )
				PairingCode.Forget();
			else
				State = BridgeState.Missing;
		}
		finally
		{
			is_checking = false;
			since_check = 0;
		}
	}

	private static async Task Pair( BridgeConnection bridge )
	{
		await bridge.Pair( PairingCode.Load() );
		State = bridge.IsOutdated ? BridgeState.Outdated : BridgeState.Ready;
	}

	private static void Drop()
	{
		connection = null;
		State = BridgeState.Missing;
		since_check = CHECK_SECONDS;
	}
}
