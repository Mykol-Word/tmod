using System;

// what is behind the main menu: props held in the air by a physgun, seen by a camera that drifts
public sealed class MenuBackdrop : Component
{
	private const float DRIFT_SECONDS = 24f;
	private const float BOB_SECONDS = 5f;
	private const string HAND = "hold_R";

	[Property, Group( "Camera" )] public GameObject Eye { get; set; }
	[Property, Group( "Camera" ), Description( "how far the camera turns to each side" )] public Angles Drift { get; set; } = new( 0.8f, 3f, 0f );

	[Property, Group( "Props" ), Description( "everything that floats" )] public List<GameObject> Floating { get; set; } = [];
	[Property, Group( "Props" )] public float BobHeight { get; set; } = 3f;
	[Property, Group( "Props" ), Description( "degrees a second" )] public float TurnSpeed { get; set; } = 6f;

	[Property, Group( "Ground" )] public ModelRenderer Ground { get; set; }
	[Property, Group( "Ground" ), Description( "a gmod material, shown as it is on maps" )] public string GroundMaterial { get; set; } = "nature/grassfloor002a";
	[Property, Group( "Ground" ), Description( "how often the material repeats" )] public float GroundTiles { get; set; } = 60f;

	[Property, Group( "Physgun" ), Description( "whose hand the physgun is in" )] public SkinnedModelRenderer Holder { get; set; }
	[Property, Group( "Physgun" )] public GameObject Weapon { get; set; }
	[Property, Group( "Physgun" ), Description( "what the beam ends at" )] public GameObject Held { get; set; }

	private readonly List<Vector3> places = [];
	private Physgun physgun;
	private Rotation start;

	protected override void OnAwake()
	{
		physgun = AddComponent<Physgun>();
	}

	protected override void OnStart()
	{
		var grass = StandInMaterials.For( GroundMaterial ).CreateCopy();
		grass.Set( "g_vTiles", new Vector2( GroundTiles ) );
		Ground.MaterialOverride = grass;
		start = Eye.WorldRotation;
		places.AddRange( Floating.Select( prop => prop.WorldPosition ) );
	}

	protected override void OnPreRender()
	{
		if ( Holder.GetAttachment( HAND ) is not { } hand )
			return;

		Weapon.WorldTransform = hand.WithScale( Weapon.WorldScale );
		var muzzle = Weapon.GetComponent<BaseWeaponModel>().GetMuzzleTransform();
		physgun.UpdateBeam( muzzle, muzzle.Forward, Held.WorldPosition, -muzzle.Forward, true, Physgun.DefaultBeamColor );
	}

	protected override void OnUpdate()
	{
		var turn = Time.Now * MathF.Tau / DRIFT_SECONDS;
		Eye.WorldRotation = start * Rotation.From( Drift.pitch * MathF.Sin( turn * 2 ), Drift.yaw * MathF.Sin( turn ), 0 );

		for ( var i = 0; i < Floating.Count; i++ )
		{
			Floating[i].WorldPosition = places[i] + Vector3.Up * BobHeight * MathF.Sin( Time.Now * MathF.Tau / BOB_SECONDS + i );
			Floating[i].WorldRotation *= Rotation.FromYaw( TurnSpeed * Time.Delta * (i % 2 == 0 ? 1 : -1) );
		}
	}
}
