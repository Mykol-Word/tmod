using Sandbox.Citizen;

// the citizen only ships with the older kind of animation graph that this helper drives
#pragma warning disable CS0618

// a shipped weapon shown in place of a gmod one
public sealed record WeaponStandIn( string Path, CitizenAnimationHelper.HoldTypes HoldType )
{
	public Model WorldModel => Model.Load( $"weapons/{Path}.vmdl" );
}
