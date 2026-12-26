using System;

// where the bones of one model on show are, for changing them on top of its animation
public sealed class BonePose
{
	private readonly SkinnedModelRenderer shown;
	private readonly BoneCollection.Bone[] bones;
	private readonly Transform[] rests;

	// the same model unseen, as one whose bones are put somewhere no longer tells where its animation has them
	private SkinnedModelRenderer animated;
	private bool is_posed;

	// for models that stand in for others, which bone each of the other's is and what turns it into that, or null
	public IReadOnlyList<(int Index, Rotation Turn)?> Map { get; init; }

	// what the unseen model is on, for shown ones that are stretched to one side, whose bones the engine cannot tell the places of
	public GameObject Unstretched { get; init; }

	// where each bone is in the model
	public Transform[] Places { get; }

	// true while the model shows these places and not just its animation
	public bool IsPosed => is_posed;

	// everything that has to play the model's animations
	public SkinnedModelRenderer[] Renderers { get; private set; }

	public BonePose( SkinnedModelRenderer shown )
	{
		this.shown = shown;
		Renderers = [shown];
		bones = shown.Model.Bones.AllBones.ToArray();
		rests = bones.Select( bone => bone.Parent is null ? bone.LocalTransform : bone.Parent.LocalTransform.ToLocal( bone.LocalTransform ) ).ToArray();
		Places = bones.Select( bone => bone.LocalTransform ).ToArray();
	}

	// takes in where the animation has the bones, returning false while nothing is on screen yet
	public bool Read()
	{
		if ( (is_posed || Unstretched is not null) && !animated.IsValid() )
			AddAnimated();

		var source = animated.IsValid() ? animated : shown;

		if ( !source.SceneModel.IsValid() || !shown.SceneModel.IsValid() )
			return false;

		if ( source != shown )
			Follow();

		foreach ( var bone in bones )
		{
			var local = source.SceneModel.GetBoneLocalTransform( bone.Index );
			Places[bone.Index] = bone.Parent is null ? local : Places[bone.Parent.Index].ToWorld( local );
		}

		return true;
	}

	// puts the bones where a model at rest has them, except for those that are somewhere else
	public void Rest( IReadOnlyDictionary<int, Transform> fixed_places )
	{
		var fixed_bones = Translate( fixed_places, ( place, turn ) => place.WithRotation( place.Rotation * turn.Inverse ) );

		foreach ( var bone in bones )
		{
			var place = bone.Parent is null ? rests[bone.Index] : Places[bone.Parent.Index].ToWorld( rests[bone.Index] );

			// a stand-in has limbs of its own length, so only where they point is taken over
			if ( fixed_bones.TryGetValue( bone.Index, out var found ) )
				place = Map is null || !HangsFromFixed( bone ) ? found : place.WithRotation( found.Rotation );

			Places[bone.Index] = place;
		}

		bool HangsFromFixed( BoneCollection.Bone bone )
		{
			for ( var parent = bone.Parent; parent is not null; parent = parent.Parent )
			{
				if ( fixed_bones.ContainsKey( parent.Index ) )
					return true;
			}

			return false;
		}
	}

	// moves and turns bones, along with everything that hangs from them
	public void Shift( IReadOnlyDictionary<int, BoneShift> shifts )
	{
		if ( shifts.Count == 0 )
			return;

		var before = Places.ToArray();
		var moves = Translate( shifts, ( shift, turn ) => (shift.Position, Rotation: turn * Rotation.From( shift.Angles.X, shift.Angles.Y, shift.Angles.Z ) * turn.Inverse, shift.Scale) );

		foreach ( var bone in bones )
		{
			var local = bone.Parent is null ? before[bone.Index] : before[bone.Parent.Index].ToLocal( before[bone.Index] );

			if ( moves.TryGetValue( bone.Index, out var move ) )
			{
				local.Position += FindTurn( bone.Parent ) * (Vector3)move.Position;
				local.Rotation *= move.Rotation;
			}

			Places[bone.Index] = bone.Parent is null ? local : Places[bone.Parent.Index].ToWorld( local );
		}

		// stretching a bone leaves the ones that hang from it as they are
		foreach ( var (index, move) in moves )
		{
			Places[index] = Places[index].WithScale( GetScale( move.Scale ) );
		}
	}

	// lets lua put bones somewhere in the world itself
	public void Build( ClientLua lua, LuaEntity entity )
	{
		BoneApi.BuildBones( lua, entity );
		var world = shown.WorldTransform;

		foreach ( var (index, place) in Translate( entity.BonePlaces, ( place, turn ) => new Transform( place.Position, Rotation.From( place.Angles.X, place.Angles.Y, place.Angles.Z ) * turn.Inverse, GetScale( place.Scale ) ) ) )
		{
			Places[index] = world.ToLocal( place );
		}
	}

	// shows the model with its bones in their places
	public void Write()
	{
		if ( !shown.SceneModel.IsValid() )
			return;

		is_posed = true;

		for ( var i = 0; i < Places.Length; i++ )
		{
			shown.SceneModel.SetBoneOverride( i, Places[i] );
		}
	}

	// poses the model the way the server and lua want it, or leaves it to its animation
	public void Update( ClientLua lua, LuaEntity entity )
	{
		if ( !BoneApi.IsPosed( lua, entity ) )
			Clear();
		else if ( Read() )
			Finish( lua, entity );
	}

	// changes the places the bones have so far the way the server and lua want, and shows them
	public void Finish( ClientLua lua, LuaEntity entity )
	{
		if ( BoneApi.IsPosed( lua, entity ) )
		{
			Shift( BoneApi.GetShifts( lua, entity, Map?.Count ?? Places.Length ) );
			Build( lua, entity );
		}

		Write();
	}

	// goes back to showing the animation
	public void Clear()
	{
		if ( !is_posed )
			return;

		is_posed = false;
		shown.SceneModel?.ClearBoneOverrides();
		animated?.Destroy();
		animated = null;
		Renderers = [shown];
	}

	// returns where a bone is in the world, by the name it has in the model or in the one that this stands in for
	public Transform? GetPlace( string name, StandInSkeleton skeleton = null )
	{
		if ( skeleton is null )
			return shown.Model.Bones.GetBone( name ) is { } bone ? GetPlace( bone.Index ) : null;

		if ( Map.ElementAtOrDefault( skeleton.Bones.ToList().FindIndex( known => known.Equals( name, StringComparison.OrdinalIgnoreCase ) ) ) is not { } match )
			return null;

		var place = GetPlace( match.Index );
		return place.WithRotation( place.Rotation * match.Turn );
	}

	private Transform GetPlace( int index )
	{
		return is_posed || !shown.TryGetBoneTransform( bones[index], out var place ) ? shown.WorldTransform.ToWorld( Places[index] ) : place;
	}

	// returns what belongs to bones by the numbers they have here, leaving out those this model does not have
	private Dictionary<int, TResult> Translate<TValue, TResult>( IReadOnlyDictionary<int, TValue> values, Func<TValue, Rotation, TResult> convert )
	{
		var found = new Dictionary<int, TResult>();

		foreach ( var (index, value) in values )
		{
			if ( index < 0 || index >= (Map?.Count ?? bones.Length) )
				continue;

			if ( (Map is null ? (index, Rotation.Identity) : Map[index]) is { } match )
				found[match.Index] = convert( value, match.Turn );
		}

		return found;
	}

	// returns what turns one of this model's bones into the one it stands in for
	private Rotation FindTurn( BoneCollection.Bone bone )
	{
		return bone is null ? Rotation.Identity : Map?.FirstOrDefault( match => match?.Index == bone.Index )?.Turn ?? Rotation.Identity;
	}

	private void AddAnimated()
	{
		animated = (Unstretched ?? shown.GameObject).AddComponent<SkinnedModelRenderer>();
		Renderers = [shown, animated];
		animated.Model = shown.Model;
		animated.UseAnimGraph = shown.UseAnimGraph;

		if ( shown.UseAnimGraph )
			animated.Animation.Graph = shown.Animation.Graph;
	}

	// plays what the shown model does, if that is one chosen animation
	private void Follow()
	{
		animated.SceneModel.RenderingEnabled = false;

		if ( shown.UseAnimGraph || shown.Sequence.Name is not { Length: > 0 } name )
			return;

		if ( animated.Sequence.Name != name )
			animated.Sequence.Name = name;

		animated.Sequence.PlaybackRate = 0;
		animated.Sequence.TimeNormalized = shown.Sequence.TimeNormalized;
	}

	// returns how much to stretch a bone by, which the engine only does evenly
	private static float GetScale( System.Numerics.Vector3 scale )
	{
		return float.IsFinite( scale.X + scale.Y + scale.Z ) ? (scale.X + scale.Y + scale.Z) / 3 : 0;
	}
}
