using System;

// what a gun can be seen or heard doing
public enum WeaponAct
{
	Shot,
	Double,
	Charge,
	Dry,
	Reload,
	Load,
	Pump
}

// what the server last said about the gun in hand, where a clip below 0 means that it has none
public readonly record struct WeaponState( int Clip, int Reserve, int Secondary, double NextPrimary, double NextSecondary, bool NeedsPump, bool UsesAmmo );

// what the player holds down or just pressed
public readonly record struct WeaponKeys( bool IsAttacking, bool HasAttacked, bool IsAltAttacking, bool HasReloaded );

// finds what a gun of gmod's own does from how its state changes, as servers leave showing that to whoever fires it
public sealed class WeaponWatch
{
	private const double REPLY_SECONDS = 0.5;
	private const double ANSWER_SECONDS = 1;

	private readonly List<WeaponAct> acts = new();
	private WeaponState last;
	private double asked = double.MinValue;
	private double foreseen = double.MinValue;

	// true if the last shot was shown before the server told of it
	public bool IsForeseen { get; private set; }

	// begins with a gun that was just drawn
	public void Start( WeaponState state )
	{
		last = state;
		asked = double.MinValue;
		foreseen = double.MinValue;
	}

	// returns what the gun did since the last call, given the time here and the server's, and if a shot may be shown before the server tells of it
	public IReadOnlyList<WeaponAct> Follow( WeaponState state, WeaponKeys keys, double now, double server_time, bool can_foresee )
	{
		acts.Clear();
		IsForeseen = false;

		if ( keys.HasReloaded )
			asked = now;

		// a grenade that is held back can be ready sooner once it is thrown
		if ( state.NextPrimary > last.NextPrimary || state.Clip < 0 && state.Reserve < last.Reserve )
			Read( state, keys, now );

		if ( keys.HasAttacked && acts.Count == 0 && server_time >= state.NextPrimary )
			Attack( state, now, can_foresee );

		last = state;
		return acts;
	}

	// finds what made the gun busy
	private void Read( WeaponState state, WeaponKeys keys, double now )
	{
		var used = state.Clip >= 0 ? last.Clip - state.Clip : last.Reserve - state.Reserve;

		if ( state.Secondary < last.Secondary )
			acts.Add( WeaponAct.Double );
		else if ( !state.UsesAmmo )
			ReadUnlimited( state, keys );
		else if ( used > 0 )
			ReadShot( used > 1 && state.NeedsPump ? WeaponAct.Double : WeaponAct.Shot, now );
		else if ( last.NeedsPump && !state.NeedsPump )
			acts.Add( WeaponAct.Pump );
		else if ( state.Clip == last.Clip + 1 )
			acts.Add( WeaponAct.Load );
		else if ( keys.IsAltAttacking && state.Secondary > 0 )
			acts.Add( WeaponAct.Charge );
		else if ( state.Clip == last.Clip && state.Clip >= 0 && state.Reserve > 0 && (state.Clip == 0 || now - asked < REPLY_SECONDS) )
			acts.Add( WeaponAct.Reload );
	}

	// what hits nothing leaves the second attack ready
	private void ReadUnlimited( WeaponState state, WeaponKeys keys )
	{
		if ( keys.IsAttacking )
			acts.Add( state.NextSecondary > last.NextSecondary ? WeaponAct.Shot : WeaponAct.Dry );
	}

	// adds a shot unless it was already shown
	private void ReadShot( WeaponAct act, double now )
	{
		if ( now - foreseen > ANSWER_SECONDS )
			acts.Add( act );

		foreseen = double.MinValue;
	}

	// shows what a press does before the server answers
	private void Attack( WeaponState state, double now, bool can_foresee )
	{
		if ( !state.UsesAmmo )
			return;

		if ( (state.Clip >= 0 ? state.Clip : state.Reserve) == 0 )
		{
			acts.Add( WeaponAct.Dry );
		}
		else if ( can_foresee && state.Clip > 0 && !state.NeedsPump && now - foreseen > ANSWER_SECONDS )
		{
			acts.Add( WeaponAct.Shot );
			foreseen = now;
			IsForeseen = true;
		}
	}
}
