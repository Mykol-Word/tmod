using System;

// holds a view model made for gmod with s&box's arms, as gmod's own hands are not sent by servers
public sealed class BorrowedArms
{
	private const string MODEL = "weapons/shared/first_person/v_first_person_arms_human.vmdl";
	private const string PREFIX = "ValveBiped.Bip01_";

	// where the arm of a side that the weapon leaves out goes, so that it is never seen
	private static readonly Vector3 AWAY = Vector3.Down * 100000;

	// each bone of ours, valve's for it without its side, and the pair of ours and of valve's that says which way it points
	private static readonly (string Bone, string Valve, string From, string To, string ValveFrom, string ValveTo)[] BONES =
	{
		("arm_upper", "UpperArm", "arm_upper", "arm_lower", "UpperArm", "Forearm"),
		("arm_lower", "Forearm", "arm_lower", "hand", "Forearm", "Hand"),
		("hand", "Hand", "hand", "finger_middle_0", "Hand", "Finger2"),
		("finger_thumb_0", "Finger0", "finger_thumb_0", "finger_thumb_1", "Finger0", "Finger01"),
		("finger_thumb_1", "Finger01", "finger_thumb_1", "finger_thumb_2", "Finger01", "Finger02"),
		("finger_thumb_2", "Finger02", "finger_thumb_1", "finger_thumb_2", "Finger01", "Finger02"),
		("finger_index_0", "Finger1", "finger_index_0", "finger_index_1", "Finger1", "Finger11"),
		("finger_index_1", "Finger11", "finger_index_1", "finger_index_2", "Finger11", "Finger12"),
		("finger_index_2", "Finger12", "finger_index_1", "finger_index_2", "Finger11", "Finger12"),
		("finger_middle_0", "Finger2", "finger_middle_0", "finger_middle_1", "Finger2", "Finger21"),
		("finger_middle_1", "Finger21", "finger_middle_1", "finger_middle_2", "Finger21", "Finger22"),
		("finger_middle_2", "Finger22", "finger_middle_1", "finger_middle_2", "Finger21", "Finger22"),
		("finger_ring_0", "Finger3", "finger_ring_0", "finger_ring_1", "Finger3", "Finger31"),
		("finger_ring_1", "Finger31", "finger_ring_1", "finger_ring_2", "Finger31", "Finger32"),
		("finger_ring_2", "Finger32", "finger_ring_1", "finger_ring_2", "Finger31", "Finger32"),
		("finger_pinky_0", "Finger4", "finger_pinky_0", "finger_pinky_1", "Finger4", "Finger41"),
		("finger_pinky_1", "Finger41", "finger_pinky_1", "finger_pinky_2", "Finger41", "Finger42"),
		("finger_pinky_2", "Finger42", "finger_pinky_1", "finger_pinky_2", "Finger41", "Finger42")
	};

	// a bone of ours: which it hangs from and how, and valve's it follows, if any, with what turns that one's rotation into its own
	private sealed record Link( int Index, int Parent, Transform Local, int Valve, Rotation Turn, bool IsAway );

	private readonly SkinnedModelRenderer source;
	private readonly SkinnedModelRenderer renderer;
	private readonly List<Link> links = new();
	private readonly Transform[] pose;

	// where the view model's own bones are
	private readonly Transform[] held;

	private BorrowedArms( SkinnedModelRenderer source )
	{
		this.source = source;
		renderer = new GameObject( source.GameObject, true, "arms" ).AddComponent<SkinnedModelRenderer>( false );
		renderer.Model = Model.Load( MODEL );
		renderer.UseAnimGraph = false;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		pose = new Transform[renderer.Model.BoneCount];
		held = new Transform[source.Model.BoneCount];

		foreach ( var bone in renderer.Model.Bones.AllBones )
		{
			var rest = bone.LocalTransform;
			var local = bone.Parent is null ? rest : bone.Parent.LocalTransform.ToLocal( rest );
			var side = bone.Name.Contains( "_L" ) ? "L" : bone.Name.Contains( "_R" ) ? "R" : "";
			var is_away = side.Length > 0 && !source.Model.Bones.HasBone( $"{PREFIX}{side}_Hand" );
			var match = side.Length > 0 ? BONES.FirstOrDefault( entry => $"{entry.Bone}_{side}" == bone.Name ) : default;
			var valve = match.Bone is null ? null : source.Model.Bones.GetBone( $"{PREFIX}{side}_{match.Valve}" );
			links.Add( new Link( bone.Index, bone.Parent?.Index ?? -1, local, valve?.Index ?? -1, valve is null ? Rotation.Identity : GetTurn( match, side, rest, valve.LocalTransform ), is_away ) );
		}
	}

	// starts holding a view model, returning null if it is not made to be held
	public static BorrowedArms Create( SkinnedModelRenderer source )
	{
		return source.Model.Bones.HasBone( $"{PREFIX}R_Hand" ) || source.Model.Bones.HasBone( $"{PREFIX}L_Hand" ) ? new BorrowedArms( source ) : null;
	}

	// shows or hides the arms
	public void Show( bool is_shown )
	{
		renderer.Enabled = is_shown;
	}

	// poses the arms the way the view model holds them now
	public void Update()
	{
		if ( !renderer.Enabled || renderer.SceneModel is not { } model || !source.SceneModel.IsValid() )
			return;

		foreach ( var bone in source.Model.Bones.AllBones )
		{
			var local = source.SceneModel.GetBoneLocalTransform( bone.Index );
			held[bone.Index] = bone.Parent is null ? local : held[bone.Parent.Index].ToWorld( local );
		}

		foreach ( var link in links )
		{
			var place = link.Parent < 0 ? link.Local : pose[link.Parent].ToWorld( link.Local );

			if ( link.IsAway )
				place.Position = AWAY;
			else if ( link.Valve >= 0 )
				place = new Transform( held[link.Valve].Position, held[link.Valve].Rotation * link.Turn );

			pose[link.Index] = place;
			model.SetBoneOverride( link.Index, place );
		}
	}

	// returns what turns valve's bone into ours pointing the same way, going by how both rest
	private Rotation GetTurn( (string Bone, string Valve, string From, string To, string ValveFrom, string ValveTo) match, string side, Transform rest, Transform valve )
	{
		Vector3 Ours( string name )
		{
			return FindRest( renderer.Model, $"{name}_{side}" ).Position;
		}

		Vector3 Theirs( string name )
		{
			return FindRest( source.Model, $"{PREFIX}{side}_{name}" ).Position;
		}

		var ours = GetFrame( Ours( match.To ) - Ours( match.From ), Ours( "finger_pinky_0" ) - Ours( "finger_index_0" ) );
		var theirs = GetFrame( Theirs( match.ValveTo ) - Theirs( match.ValveFrom ), Theirs( "Finger4" ) - Theirs( "Finger1" ) );
		return valve.Rotation.Inverse * theirs * ours.Inverse * rest.Rotation;
	}

	// returns the rotation of what points along one direction with its side towards another
	private static Rotation GetFrame( Vector3 along, Vector3 across )
	{
		return Rotation.LookAt( along.Normal, Vector3.Cross( along, across ).Normal );
	}

	// returns where a bone rests in its model, or its middle if it has none by that name
	private static Transform FindRest( Model model, string bone )
	{
		return model.Bones.GetBone( bone )?.LocalTransform ?? Transform.Zero;
	}
}
