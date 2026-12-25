using System;
using Sandbox.Animation;

// one of s&box's people dressed as a gmod character whose model is not here
public sealed class StandInPerson
{
	public const string MODEL = "models/citizen_human/human.vmdl";
	private const string GRAPH = "animations/sandbox_player.ag";
	private const string SHIRTS = "/shirt/";

	// how far the eyes are above the bone of the head
	private const float EYE_HEIGHT = 4;

	private readonly List<SkinnedModelRenderer> shirts;

	// the colours of clothes and the body by themselves
	private readonly Dictionary<ModelRenderer, Color> tints;

	// what gmod calls the bones of the person this stands in for, and where they are
	private readonly StandInSkeleton skeleton;

	public BonePose Pose { get; }

	// dresses someone like a model, with the seed deciding what that leaves open
	public StandInPerson( SkinnedModelRenderer renderer, string model, int seed )
	{
		Dresser.GetOrCreate( renderer ).Apply( Outfits.Create( model, seed ) );
		shirts = renderer.GameObject.GetComponentsInChildren<SkinnedModelRenderer>().Where( part => part.Model.ResourcePath.Contains( SHIRTS ) ).ToList();
		tints = renderer.GameObject.GetComponentsInChildren<ModelRenderer>().ToDictionary( part => part, part => part.Tint );
		skeleton = StandInSkeleton.FindOrUsual( model );
		Pose = new BonePose( renderer ) { Map = BorrowedMotion.CreateMap( skeleton, renderer.Model ) };
	}

	// adds someone without clothes who moves like a player
	public static SkinnedModelRenderer AddBody( GameObject holder )
	{
		var renderer = holder.AddComponent<SkinnedModelRenderer>();
		renderer.Model = Model.Load( MODEL );
		renderer.Animation.Graph = Graph.Load( GRAPH );
		return renderer;
	}

	// returns where one of gmod's bones is in the world, or null if a person has none like it
	public Transform? GetBone( string name )
	{
		return Pose.GetPlace( name, skeleton );
	}

	// returns where one of the attachments gmod's players have is from where their bones are, or null if they have none like it
	public static Transform? FindAttachment( string name, Func<string, Transform?> get_bone, Rotation facing )
	{
		return name.ToLowerInvariant() switch
		{
			"eyes" or "forward" => FaceForward( "ValveBiped.Bip01_Head1" )?.Add( Vector3.Up * EYE_HEIGHT, true ),
			"mouth" => FaceForward( "ValveBiped.Bip01_Head1" ),
			"chest" => FaceForward( "ValveBiped.Bip01_Spine2" ),
			"anim_attachment_rh" => get_bone( "ValveBiped.Bip01_R_Hand" ),
			"anim_attachment_lh" => get_bone( "ValveBiped.Bip01_L_Hand" ),
			_ => null
		};

		// these are turned the way the whole person is, unlike bones
		Transform? FaceForward( string bone )
		{
			return get_bone( bone )?.WithRotation( facing );
		}
	}

	// returns where a bone is in a person standing still, by the name it has in the model they stand in for, or null
	public static Transform? FindRest( StandInSkeleton skeleton, string name )
	{
		var person = Model.Load( MODEL );
		var index = skeleton.Bones.ToList().FindIndex( known => known.Equals( name, StringComparison.OrdinalIgnoreCase ) );

		if ( BorrowedMotion.CreateMap( skeleton, person ).ElementAtOrDefault( index ) is not { } match )
			return null;

		var place = person.Bones.AllBones[match.Index].LocalTransform;
		return place.WithRotation( place.Rotation * match.Turn );
	}

	// shows the colour a player chose, brightened as it only tints clothes that are not white here
	public void SetColour( Vector3 colour )
	{
		var most = MathF.Max( colour.x, MathF.Max( colour.y, colour.z ) );

		foreach ( var shirt in shirts )
		{
			tints[shirt] = shirt.Tint = most <= 0 ? Color.White : new Color( colour.x / most, colour.y / most, colour.z / most );
		}
	}

	// returns the colour a part of the person has by itself
	public Color GetTint( ModelRenderer part )
	{
		return tints.GetValueOrDefault( part, Color.White );
	}
}
