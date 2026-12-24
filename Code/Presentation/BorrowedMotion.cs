using System;

// moves a gmod player model with the animations of one of s&box's people, as servers do not send gmod's own
public sealed class BorrowedMotion
{
	// the shipped person's bone for each of valve's, and the bone after it where the limb's direction matters
	private static readonly Dictionary<string, (string Bone, string Next)> BONES = new( StringComparer.OrdinalIgnoreCase )
	{
		["Pelvis"] = ("pelvis", null),
		["Spine"] = ("spine_0", null),
		["Spine1"] = ("spine_1", null),
		["Spine2"] = ("spine_2", null),
		["Neck1"] = ("neck_0", null),
		["Head1"] = ("head", null),
		["L_Clavicle"] = ("clavicle_L", "L_UpperArm"),
		["L_UpperArm"] = ("arm_upper_L", "L_Forearm"),
		["L_Forearm"] = ("arm_lower_L", "L_Hand"),
		["L_Hand"] = ("hand_L", null),
		["R_Clavicle"] = ("clavicle_R", "R_UpperArm"),
		["R_UpperArm"] = ("arm_upper_R", "R_Forearm"),
		["R_Forearm"] = ("arm_lower_R", "R_Hand"),
		["R_Hand"] = ("hand_R", null),
		["L_Thigh"] = ("leg_upper_L", "L_Calf"),
		["L_Calf"] = ("leg_lower_L", "L_Foot"),
		["L_Foot"] = ("ankle_L", "L_Toe0"),
		["L_Toe0"] = ("ball_L", null),
		["R_Thigh"] = ("leg_upper_R", "R_Calf"),
		["R_Calf"] = ("leg_lower_R", "R_Foot"),
		["R_Foot"] = ("ankle_R", "R_Toe0"),
		["R_Toe0"] = ("ball_R", null)
	};

	private const string PREFIX = "ValveBiped.Bip01_";
	private const string ROOT = "Pelvis";

	// one bone of the model, with how to turn the person's rotation of theirs into one for it
	private sealed record Link( int Index, int Parent, Transform Local, string Source, Rotation Turn );

	private readonly SkinnedModelRenderer source;
	private readonly SkinnedModelRenderer target;
	private readonly List<Link> links = new();
	private readonly Transform[] pose;
	private readonly float scale;
	private readonly Vector3 source_hips;
	private readonly Vector3 target_hips;

	private BorrowedMotion( SkinnedModelRenderer source, SkinnedModelRenderer target )
	{
		this.source = source;
		this.target = target;
		pose = new Transform[target.Model.BoneCount];
		source_hips = FindRest( source.Model, BONES[ROOT].Bone ).Position;
		target_hips = FindRest( target.Model, PREFIX + ROOT ).Position;
		scale = target_hips.z / source_hips.z;

		foreach ( var bone in target.Model.Bones.AllBones )
		{
			var rest = bone.LocalTransform;
			var parent = bone.Parent;
			links.Add( new Link( bone.Index, parent?.Index ?? -1, parent is null ? rest : parent.LocalTransform.ToLocal( rest ), FindSource( bone.Name )?.Bone, GetTurn( bone.Name, rest ) ) );
		}
	}

	// returns true if a model has the skeleton gmod's players share
	public static bool Fits( Model model )
	{
		return model.Bones.HasBone( PREFIX + ROOT );
	}

	// starts moving one model with another's animations
	public static BorrowedMotion Create( SkinnedModelRenderer source, SkinnedModelRenderer target )
	{
		return new BorrowedMotion( source, target );
	}

	// poses the model the way the person is posed now
	public void Update()
	{
		// a hidden person still has to be animated
		source.SceneModel.RenderingEnabled = false;
		var place = source.WorldTransform;

		foreach ( var link in links )
		{
			var follow = link.Parent < 0 ? link.Local : pose[link.Parent].ToWorld( link.Local );

			if ( link.Source is not null && source.TryGetBoneTransform( link.Source, out var bone ) )
			{
				bone = place.ToLocal( bone );
				follow.Rotation = bone.Rotation * link.Turn;

				if ( link.Source == BONES[ROOT].Bone )
					follow.Position = target_hips + (bone.Position - source_hips) * scale;
			}

			pose[link.Index] = follow;
			target.SceneModel.SetBoneOverride( link.Index, follow );
		}
	}

	// returns the shipped person's bone that matches one of gmod's, or null if none does
	public static string FindBone( string name )
	{
		return FindSource( name )?.Bone;
	}

	// returns where one of the model's bones is in the world, or null if it has none by that name
	public Transform? GetBone( string name )
	{
		return target.Model.Bones.GetBone( name ) is { } bone ? target.WorldTransform.ToWorld( pose[bone.Index] ) : null;
	}

	// returns where something in the person's hand goes in the model's
	public Transform MoveToHand( Transform held )
	{
		var hand = target.Model.Bones.GetBone( PREFIX + "R_Hand" );

		if ( hand is null || !source.TryGetBoneTransform( BONES["R_Hand"].Bone, out var bone ) )
			return held;

		var place = target.WorldTransform.ToWorld( pose[hand.Index] );
		return new Transform( place.Position + (held.Position - bone.Position) * scale, held.Rotation );
	}

	// returns what turns the person's bone, as it is at rest, into the model's pointing the same way
	private Rotation GetTurn( string name, Transform rest )
	{
		if ( FindSource( name ) is not { } match )
			return Rotation.Identity;

		var from = FindRest( source.Model, match.Bone );
		var turn = Rotation.Identity;

		if ( match.Next is not null && target.Model.Bones.HasBone( PREFIX + match.Next ) )
		{
			var ours = FindRest( target.Model, PREFIX + match.Next ).Position - rest.Position;
			var theirs = FindRest( source.Model, BONES[match.Next].Bone ).Position - from.Position;
			turn = Rotation.FromToRotation( ours.Normal, theirs.Normal );
		}

		return from.Rotation.Inverse * turn * rest.Rotation;
	}

	private static (string Bone, string Next)? FindSource( string name )
	{
		return name.StartsWith( PREFIX, StringComparison.OrdinalIgnoreCase ) && BONES.TryGetValue( name[PREFIX.Length..], out var match ) ? match : null;
	}

	// returns where a bone rests in its model
	private static Transform FindRest( Model model, string bone )
	{
		return model.Bones.GetBone( bone ).LocalTransform;
	}
}
