using System;

// moves a gmod player model with the animations of one of s&box's people, as servers do not send gmod's own
public sealed class BorrowedMotion
{
	private const string PREFIX = "ValveBiped.Bip01_";
	private const string ROOT = "Pelvis";

	// the shipped person's bone for one of valve's, the pair of valve's that says which way it points if that matters,
	// and what turns ours into valve's on people who have no model of their own, measured on models made for gmod
	private sealed record Match( string Bone, string From = null, string To = null, Rotation? Turn = null );

	private static readonly Dictionary<string, Match> BONES = CreateBones();

	// gmod's names for the bones every person here has
	public static readonly IReadOnlyList<string> NAMES = BONES.Keys.Select( name => PREFIX + name ).ToList();

	// one bone of the model, with how to turn the person's rotation of theirs into one for it
	private sealed record Link( int Index, int Parent, Transform Local, string Source, Rotation Turn );

	private readonly SkinnedModelRenderer source;
	private readonly SkinnedModelRenderer target;
	private readonly List<Link> links = new();
	private readonly Transform[] pose;
	private readonly float scale;
	private readonly Vector3 source_hips;
	private readonly Vector3 target_hips;

	// turns the model, as it rests, to face the way the person does
	private readonly Rotation facing;

	private BorrowedMotion( SkinnedModelRenderer source, SkinnedModelRenderer target )
	{
		this.source = source;
		this.target = target;
		pose = new Transform[target.Model.BoneCount];
		source_hips = FindRest( source.Model, BONES[ROOT].Bone ).Position;
		facing = Rotation.FromToRotation( GetLeft( target.Model, $"{PREFIX}L_Thigh", $"{PREFIX}R_Thigh" ), GetLeft( source.Model, BONES["L_Thigh"].Bone, BONES["R_Thigh"].Bone ) );
		target_hips = facing * FindRest( target.Model, PREFIX + ROOT ).Position;
		scale = target_hips.z / source_hips.z;

		foreach ( var bone in target.Model.Bones.AllBones )
		{
			var rest = bone.LocalTransform;
			var parent = bone.Parent;
			links.Add( new Link( bone.Index, parent?.Index ?? -1, parent is null ? rest : parent.LocalTransform.ToLocal( rest ), FindMatch( bone.Name )?.Bone, GetTurn( bone.Name, rest ) ) );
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

	// returns where one of gmod's bones is on a shipped person, or null if they have none like it
	public static Transform? FindBone( SkinnedModelRenderer person, string name )
	{
		return FindMatch( name ) is { } match && person.TryGetBoneTransform( match.Bone, out var place ) ? place.WithRotation( place.Rotation * (match.Turn ?? Rotation.Identity) ) : null;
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
		return FindMatch( name ) is { } match ? FindRest( source.Model, match.Bone ).Rotation.Inverse * GetLimbTurn( match ) * rest.Rotation : Rotation.Identity;
	}

	// returns what turns a limb of the model, as it rests, to point the way the person's does
	private Rotation GetLimbTurn( Match match )
	{
		if ( match.To is null || !target.Model.Bones.HasBone( PREFIX + match.From ) || !target.Model.Bones.HasBone( PREFIX + match.To ) )
			return facing;

		var ours = facing * (FindRest( target.Model, PREFIX + match.To ).Position - FindRest( target.Model, PREFIX + match.From ).Position);
		var theirs = FindRest( source.Model, BONES[match.To].Bone ).Position - FindRest( source.Model, BONES[match.From].Bone ).Position;
		return Rotation.FromToRotation( ours.Normal, theirs.Normal ) * facing;
	}

	// returns the direction from the right leg to the left one at rest, seen from above
	private static Vector3 GetLeft( Model model, string left, string right )
	{
		return model.Bones.HasBone( left ) && model.Bones.HasBone( right ) ? (FindRest( model, left ).Position - FindRest( model, right ).Position).WithZ( 0 ).Normal : Vector3.Left;
	}

	private static Match FindMatch( string name )
	{
		return name.StartsWith( PREFIX, StringComparison.OrdinalIgnoreCase ) ? BONES.GetValueOrDefault( name[PREFIX.Length..] ) : null;
	}

	// returns the shipped person's bones by valve's names for them
	private static Dictionary<string, Match> CreateBones()
	{
		var upside_down = new Rotation( 1, 0, 0, 0 );
		var bones = new Dictionary<string, Match>( StringComparer.OrdinalIgnoreCase )
		{
			["Pelvis"] = new( "pelvis", Turn: new Rotation( 0.5f, 0.5f, 0.5f, -0.5f ) ),
			["Spine"] = new( "spine_0" ),
			["Spine1"] = new( "spine_1" ),
			["Spine2"] = new( "spine_2" ),
			["Spine4"] = new( "spine_2" ),
			["Neck1"] = new( "neck_0", Turn: upside_down ),
			["Head1"] = new( "head", Turn: new Rotation( 0.992f, 0.124f, 0, 0 ) )
		};

		foreach ( var side in new[] { "L", "R" } )
		{
			// the right side is the left one's mirror image
			var sign = side == "L" ? 1 : -1;

			void Add( string name, string bone, string from, string to, Rotation? turn = null )
			{
				var mirrored = turn is { } left ? new Rotation( left.x * sign, left.y * sign, left.z, left.w ) : (Rotation?)null;
				bones[$"{side}_{name}"] = new Match( $"{bone}_{side}", $"{side}_{from}", $"{side}_{to}", mirrored );
			}

			Add( "Clavicle", "clavicle", "Clavicle", "UpperArm", new Rotation( -0.731f, 0.144f, -0.062f, 0.664f ) );
			Add( "UpperArm", "arm_upper", "UpperArm", "Forearm", new Rotation( -0.99f, 0, 0, 0.14f ) );
			Add( "Forearm", "arm_lower", "Forearm", "Hand", new Rotation( -0.976f, 0, 0, 0.218f ) );
			Add( "Hand", "hand", "Forearm", "Hand", new Rotation( -0.642f, 0.088f, 0, 0.762f ) );
			Add( "Thigh", "leg_upper", "Thigh", "Calf", new Rotation( -0.999f, 0, 0, 0.047f ) );
			Add( "Calf", "leg_lower", "Calf", "Foot", new Rotation( -0.999f, 0, 0, 0.046f ) );
			Add( "Foot", "ankle", "Foot", "Toe0", new Rotation( -0.995f, 0.048f, -0.033f, 0.075f ) );
			Add( "Toe0", "ball", "Foot", "Toe0", new Rotation( -0.993f, 0, -0.1f, 0.04f ) );

			foreach ( var (index, finger) in new[] { "thumb", "index", "middle", "ring", "pinky" }.Index() )
			{
				Add( $"Finger{index}", $"finger_{finger}_0", $"Finger{index}", $"Finger{index}1" );
				Add( $"Finger{index}1", $"finger_{finger}_1", $"Finger{index}1", $"Finger{index}2" );
				Add( $"Finger{index}2", $"finger_{finger}_2", $"Finger{index}1", $"Finger{index}2" );
			}
		}

		return bones;
	}

	// returns where a bone rests in its model
	private static Transform FindRest( Model model, string bone )
	{
		return model.Bones.GetBone( bone ).LocalTransform;
	}
}
