using System;
using Vector = System.Numerics.Vector3;

// what a bone is moved, turned and stretched by, on top of its animation
public readonly record struct BoneShift( Vector Position, Vector Angles, Vector Scale )
{
	public static readonly BoneShift NONE = new( Vector.Zero, Vector.Zero, Vector.One );
}

// gmod's functions about the skeleton of models: bones, hit boxes, faces and what blends animations
public static class BoneApi
{
	private const string INVALID = "__INVALIDBONE__";
	private const string MANIPULATOR = "m_pBoneManipulator";
	private const string FACE = "m_pFlexManipulator";
	private const string BUILD = "BuildBonePositions";
	private const string RENDER_MULTIPLY = "RenderMultiply";
	private const string POSES = "m_flPoseParameter";
	private const int NETWORKED_BONES = 256;
	private const int NETWORKED_FLEXES = 96;
	private const int FOLLOW_BONE = 128;
	private const double MIDDLE = 0.5;

	private static readonly string[] POSITIONS = Name( "m_BonePos", NETWORKED_BONES );
	private static readonly string[] ANGLES = Name( "m_BoneAng", NETWORKED_BONES );
	private static readonly string[] SCALES = Name( "m_BoneScale", NETWORKED_BONES );
	private static readonly string[] JIGGLES = Name( "m_BoneJiggle", NETWORKED_BONES );
	private static readonly string[] FLEXES = Name( "m_iFlexWeights", NETWORKED_FLEXES );

	public static void Add( ClientLua lua )
	{
		AddBones( lua );
		AddShifts( lua );
		AddCallbacks( lua );
		AddPoses( lua );
		AddFaces( lua );
		AddHitBoxes( lua );
	}

	private static void AddBones( ClientLua lua )
	{
		var api = lua.Api;

		api.AddGet( "Entity:GetBoneCount", entity => lua.FindModel( entity )?.Bones.Count ?? 0 );
		api.Add( "Entity:GetBoneName", call => call.Return( FindName( lua, call.Entity( 1 ), call.Integer( 2 ) ) ?? INVALID ) );
		api.Add( "Entity:LookupBone", call => call.Return( FindIndex( lua.FindModel( call.Entity( 1 ) )?.Bones, call.String( 2 ) ) is { } index ? index : LuaValue.Nil ) );
		api.Add( "Entity:GetBoneParent", call => call.Return( GetDetails( lua, call.Entity( 1 ) ).Parents.Skip( call.Integer( 2 ) ).DefaultIfEmpty( -1 ).First() ) );
		api.Add( "Entity:BoneLength", call => call.Return( GetDetails( lua, call.Entity( 1 ) ).Lengths.ElementAtOrDefault( call.Integer( 2 ) ) ) );
		api.Add( "Entity:GetBonePosition", call =>
		{
			var entity = call.Entity( 1 );
			var (position, angles) = FindPlace( lua, entity, call.Integer( 2 ) ) ?? lua.GetPlace( entity );
			return call.Return( VectorApi.Make( api, position ), AngleApi.Make( api, angles ) );
		} );
		api.Add( "Entity:GetBoneMatrix", call =>
		{
			var entity = call.Entity( 1 );
			var bone = call.Integer( 2 );

			if ( FindPlace( lua, entity, bone ) is not { } place )
				return call.Return();

			var matrix = new LuaMatrix { Meta = api.GetClass( "VMatrix" ), Translation = place.Position };
			matrix.SetAxes( place.Angles, entity.BonePlaces.TryGetValue( bone, out var set ) ? set.Scale : GetShift( lua, entity, bone ).Scale );
			return call.Return( matrix );
		} );
		api.Add( "Entity:SetBoneMatrix", call =>
		{
			var matrix = call.Object<LuaMatrix>( 3, "VMatrix" );
			call.Entity( 1 ).BonePlaces[call.Integer( 2 )] = (matrix.Translation, matrix.Angles, matrix.Scale);
			return call.Return();
		} );
		api.Add( "Entity:SetBonePosition", call =>
		{
			call.Entity( 1 ).BonePlaces[call.Integer( 2 )] = (call.Vector( 3 ), call.Angle( 4 ), Vector.One);
			return call.Return();
		} );
		api.Add( "Entity:CopyBoneMatrix", call =>
		{
			if ( FindPlace( lua, call.Entity( 1 ), call.Integer( 2 ) ) is { } place && call[3].Reference is LuaMatrix matrix )
			{
				matrix.Translation = place.Position;
				matrix.SetAxes( place.Angles, Vector.One );
			}

			return call.Return();
		} );
		api.Add( "Entity:TranslateBoneToPhysBone", call =>
		{
			var bone = call.Integer( 2 );
			return call.Return( GetDetails( lua, call.Entity( 1 ) ).Solids.ToList().FindIndex( solid => solid.Bone == bone ) );
		} );
		api.Add( "Entity:TranslatePhysBoneToBone", call =>
		{
			var solids = GetDetails( lua, call.Entity( 1 ) ).Solids;
			return call.Return( call.Integer( 2 ) is var part && part >= 0 && part < solids.Count ? solids[part].Bone : -1 );
		} );
		api.AddGet( "Entity:GetModelPhysBoneCount", entity => GetDetails( lua, entity ).Solids.Count );
		api.Add( "Entity:FollowBone", call =>
		{
			var entity = call.Entity( 1 );
			var effects = (long)EntityApi.GetNumber( entity, "m_fEffects" );
			entity.Parent = call[2].Reference is LuaEntity { IsValid: true } parent && parent != entity ? parent : null;
			entity.Set( "m_fEffects", (double)(entity.Parent is null ? effects & ~FOLLOW_BONE : effects | FOLLOW_BONE) );
			entity.Set( "m_iParentAttachment", (double)call.Integer( 3, 0 ) );
			return call.Return();
		} );
	}

	// adds what changes how bones are posed
	private static void AddShifts( ClientLua lua )
	{
		var api = lua.Api;

		api.Add( "Entity:ManipulateBonePosition", call => Shift( lua, call, ( shift, value ) => shift with { Position = value } ) );
		api.Add( "Entity:ManipulateBoneScale", call => Shift( lua, call, ( shift, value ) => shift with { Scale = value } ) );
		api.Add( "Entity:ManipulateBoneAngles", call =>
		{
			var entity = call.Entity( 1 );
			entity.BoneShifts[call.Integer( 2 )] = GetShift( lua, entity, call.Integer( 2 ) ) with { Angles = call.Angle( 3 ) };
			return call.Return();
		} );
		api.Add( "Entity:ManipulateBoneJiggle", call =>
		{
			call.Entity( 1 ).BoneJiggles[call.Integer( 2 )] = call.Integer( 3 );
			return call.Return();
		} );
		api.Add( "Entity:GetManipulateBonePosition", call => call.Return( VectorApi.Make( api, GetShift( lua, call.Entity( 1 ), call.Integer( 2 ) ).Position ) ) );
		api.Add( "Entity:GetManipulateBoneScale", call => call.Return( VectorApi.Make( api, GetShift( lua, call.Entity( 1 ), call.Integer( 2 ) ).Scale ) ) );
		api.Add( "Entity:GetManipulateBoneAngles", call => call.Return( AngleApi.Make( api, GetShift( lua, call.Entity( 1 ), call.Integer( 2 ) ).Angles ) ) );
		api.Add( "Entity:GetManipulateBoneJiggle", call =>
		{
			var (entity, bone) = (call.Entity( 1 ), call.Integer( 2 ));
			return call.Return( entity.BoneJiggles.TryGetValue( bone, out var jiggle ) ? jiggle : IsNetworked( bone ) && FindHelper( lua, entity, MANIPULATOR ) is { } helper ? helper.GetInt( JIGGLES[bone] ) : 0 );
		} );
		api.AddGet( "Entity:HasBoneManipulations", entity => entity.BoneShifts.Count > 0 || FindHelper( lua, entity, MANIPULATOR ) is not null );

		api.Add( "Entity:EnableMatrix", call =>
		{
			if ( call.String( 2 ) == RENDER_MULTIPLY )
				call.Entity( 1 ).RenderMatrix = new LuaMatrix { Cells = [.. call.Object<LuaMatrix>( 3, "VMatrix" ).Cells] };

			return call.Return();
		} );
		api.Add( "Entity:DisableMatrix", call =>
		{
			call.Entity( 1 ).RenderMatrix = null;
			return call.Return();
		} );
	}

	private static void AddCallbacks( ClientLua lua )
	{
		var api = lua.Api;

		api.Add( "Entity:AddCallback", call =>
		{
			if ( call[3].Function is null )
				return call.Return();

			var callbacks = call.Entity( 1 ).Callbacks;

			if ( !callbacks.TryGetValue( call.String( 2 ), out var list ) )
				callbacks[call.String( 2 )] = list = new SortedList<int, LuaValue>();

			var id = list.Count == 0 ? 1 : list.Keys[^1] + 1;
			list[id] = call[3];
			return call.Return( id );
		} );
		api.Add( "Entity:RemoveCallback", call =>
		{
			call.Entity( 1 ).Callbacks.GetValueOrDefault( call.String( 2 ) )?.Remove( call.Integer( 3 ) );
			return call.Return();
		} );
		api.Add( "Entity:GetCallbacks", call =>
		{
			var found = new LuaTable();

			foreach ( var (id, function) in call.Entity( 1 ).Callbacks.GetValueOrDefault( call.String( 2 ) ) ?? [] )
			{
				found.Set( id, function );
			}

			return call.Return( found );
		} );
		api.Add( "Entity:SetupBones", call =>
		{
			var entity = call.Entity( 1 );

			// what sets bones while they are being set would never end
			if ( !lua.IsPosing )
				BuildBones( lua, entity );

			return call.Return();
		} );
		api.Add( "Entity:InvalidateBoneCache", call => call.Return() );
	}

	private static void AddPoses( ClientLua lua )
	{
		var api = lua.Api;

		api.AddGet( "Entity:GetNumPoseParameters", entity => GetDetails( lua, entity ).PoseParameters.Count );
		api.Add( "Entity:GetPoseParameterName", call => call.Return( FindRange( GetDetails( lua, call.Entity( 1 ) ).PoseParameters, call[2] )?.Range.Name ?? "" ) );
		api.Add( "Entity:LookupPoseParameter", call => call.Return( FindRange( GetDetails( lua, call.Entity( 1 ) ).PoseParameters, call[2] )?.Index ?? -1 ) );
		api.Add( "Entity:GetPoseParameterRange", call => FindRange( GetDetails( lua, call.Entity( 1 ) ).PoseParameters, call[2] ) is { } found ? call.Return( found.Range.Start, found.Range.End ) : call.Return() );
		api.Add( "Entity:GetPoseParameter", call =>
		{
			var entity = call.Entity( 1 );
			var found = FindRange( GetDetails( lua, entity ).PoseParameters, call[2] );

			if ( entity.Numbers.TryGetValue( GetPoseKey( call[2], found?.Index ), out var set ) )
				return call.Return( set );

			// the server sends these as parts of their range, which is also what lua gets here
			var sent = entity.Source?.Get( POSES ).Object as PropertyValue[];
			return call.Return( found is { } pose && pose.Index < sent?.Length ? sent[pose.Index].Float : 0 );
		} );
		api.Add( "Entity:SetPoseParameter", call =>
		{
			var entity = call.Entity( 1 );
			var found = FindRange( GetDetails( lua, entity ).PoseParameters, call[2] );
			var value = call.Number( 3 );

			// they are set in their own units, but asked for as a part of their range
			if ( found is { } pose && pose.Range.End != pose.Range.Start )
				value = Math.Clamp( (value - pose.Range.Start) / (pose.Range.End - pose.Range.Start), 0, 1 );

			entity.Set( GetPoseKey( call[2], found?.Index ), value );
			return call.Return();
		} );
		api.Add( "Entity:ClearPoseParameters", call =>
		{
			var entity = call.Entity( 1 );
			var poses = GetDetails( lua, entity ).PoseParameters;

			for ( var i = 0; i < poses.Count; i++ )
			{
				var has_middle = poses[i].Start < 0 && poses[i].End > 0;
				entity.Set( GetPoseKey( default, i ), has_middle ? MIDDLE : 0 );
			}

			return call.Return();
		} );
	}

	private static void AddFaces( ClientLua lua )
	{
		var api = lua.Api;

		api.AddGet( "Entity:GetFlexNum", entity => GetDetails( lua, entity ).Flexes.Count );
		api.Add( "Entity:GetFlexName", call => call.Return( GetDetails( lua, call.Entity( 1 ) ).Flexes.ElementAtOrDefault( call.Integer( 2 ) ).Name ?? LuaValue.Nil ) );
		api.Add( "Entity:GetFlexIDByName", call =>
		{
			var index = GetDetails( lua, call.Entity( 1 ) ).Flexes.ToList().FindIndex( flex => flex.Name.StartsWith( call.String( 2 ), StringComparison.Ordinal ) );
			return call.Return( index < 0 ? LuaValue.Nil : index );
		} );
		api.Add( "Entity:GetFlexBounds", call =>
		{
			var flex = GetDetails( lua, call.Entity( 1 ) ).Flexes.ElementAtOrDefault( call.Integer( 2 ) );
			return flex.Name is null ? call.Return() : call.Return( flex.Start, flex.End );
		} );
		api.Add( "Entity:GetFlexWeight", call =>
		{
			var (entity, flex) = (call.Entity( 1 ), call.Integer( 2 ));

			if ( flex < 0 || flex >= NETWORKED_FLEXES )
				return call.Return( 0 );

			return call.Return( entity.Numbers.TryGetValue( FLEXES[flex], out var set ) ? set : FindHelper( lua, entity, FACE )?.GetFloat( FLEXES[flex] ) ?? 0 );
		} );
		api.Add( "Entity:SetFlexWeight", call =>
		{
			if ( call.Integer( 2, -1 ) is >= 0 and < NETWORKED_FLEXES and var flex )
				call.Entity( 1 ).Set( FLEXES[flex], call.Number( 3 ) );

			return call.Return();
		} );
		api.AddNumber( "Entity", "FlexScale", "m_flFlexScale", false, 1 );
		api.AddGet( "Entity:HasFlexManipulatior", entity => FindHelper( lua, entity, FACE ) is not null );
		api.AddVector( "Entity", "EyeTarget", "m_viewtarget" );
	}

	private static void AddHitBoxes( ClientLua lua )
	{
		var api = lua.Api;

		IReadOnlyList<MdlHitBox> GetSet( LuaCall call, int index )
		{
			return GetDetails( lua, call.Entity( 1 ) ).HitBoxSets.ElementAtOrDefault( call.Integer( index, 0 ) ) ?? [];
		}

		void AddAnswer( string name, Func<LuaCall, MdlHitBox, int> answer )
		{
			api.Add( $"Entity:{name}", call => GetSet( call, 3 ) is var set && call.Integer( 2 ) is var index && index >= 0 && index < set.Count ? answer( call, set[index] ) : call.Return() );
		}

		api.AddGet( "Entity:GetHitboxSetCount", entity => GetDetails( lua, entity ).HitBoxSets.Count );
		api.AddGet( "Entity:GetHitBoxGroupCount", entity => GetDetails( lua, entity ).HitBoxSets.Count );
		api.Add( "Entity:GetHitBoxCount", call => call.Return( GetSet( call, 2 ).Count ) );
		AddAnswer( "GetHitBoxBone", ( call, box ) => call.Return( box.Bone ) );
		AddAnswer( "GetHitBoxHitGroup", ( call, box ) => call.Return( box.Group ) );
		AddAnswer( "GetHitBoxBounds", ( call, box ) => call.Return( VectorApi.Make( api, box.Mins ), VectorApi.Make( api, box.Maxs ) ) );
	}

	// returns the bones the server or lua moved from where animations put them
	public static Dictionary<int, BoneShift> GetShifts( ClientLua lua, LuaEntity entity, int bone_count )
	{
		var shifts = new Dictionary<int, BoneShift>( entity.BoneShifts );

		if ( FindHelper( lua, entity, MANIPULATOR ) is null )
			return shifts;

		for ( var bone = 0; bone < Math.Min( bone_count, NETWORKED_BONES ); bone++ )
		{
			if ( GetShift( lua, entity, bone ) is var shift && shift != BoneShift.NONE )
				shifts[bone] = shift;
		}

		return shifts;
	}

	// returns true if anything but animation decides where an entity's bones are
	public static bool IsPosed( ClientLua lua, LuaEntity entity )
	{
		return entity.BoneShifts.Count > 0 || entity.BonePlaces.Count > 0 || entity.Callbacks.ContainsKey( BUILD ) || FindHelper( lua, entity, MANIPULATOR ) is not null;
	}

	// lets lua put an entity's bones where it wants, once they are where the animation and shifts have them
	public static void BuildBones( ClientLua lua, LuaEntity entity )
	{
		if ( !entity.Callbacks.TryGetValue( BUILD, out var functions ) )
			return;

		var count = lua.FindModel( entity )?.Bones.Count ?? 0;
		entity.BonePlaces.Clear();
		lua.IsPosing = true;

		foreach ( var function in functions.Values.ToList() )
		{
			lua.Call( function, entity, count );
		}

		lua.IsPosing = false;
	}

	// returns where a bone is and how it is turned, or null if the entity has none by that number on show
	public static (Vector Position, Vector Angles)? FindPlace( ClientLua lua, LuaEntity entity, int bone )
	{
		if ( entity.BonePlaces.TryGetValue( bone, out var place ) )
			return (place.Position, place.Angles);

		return FindName( lua, entity, bone ) is { } name ? lua.World.GetBone( entity, name ) : null;
	}

	private static int Shift( ClientLua lua, LuaCall call, Func<BoneShift, Vector, BoneShift> change )
	{
		var entity = call.Entity( 1 );
		var bone = call.Integer( 2 );
		entity.BoneShifts[bone] = change( GetShift( lua, entity, bone ), call.Vector( 3 ) );
		return call.Return();
	}

	private static BoneShift GetShift( ClientLua lua, LuaEntity entity, int bone )
	{
		if ( entity.BoneShifts.TryGetValue( bone, out var shift ) )
			return shift;

		if ( !IsNetworked( bone ) || FindHelper( lua, entity, MANIPULATOR ) is not { } helper )
			return BoneShift.NONE;

		return new BoneShift( helper.GetVector( POSITIONS[bone] ), helper.GetVector( ANGLES[bone] ), helper.GetVector( SCALES[bone] ) );
	}

	private static bool IsNetworked( int bone )
	{
		return bone is >= 0 and < NETWORKED_BONES;
	}

	// returns the hidden entity in which the server sends a kind of change to another, or null
	private static Entity FindHelper( ClientLua lua, LuaEntity entity, string property )
	{
		return entity.Source is { } source && source.Class.FindSlot( property ) >= 0 && source.GetInt( property ) is var handle && handle != Entity.NO_HANDLE ? lua.Client.Entities.FindHandle( handle ) : null;
	}

	private static MdlDetails GetDetails( ClientLua lua, LuaEntity entity )
	{
		return lua.FindModel( entity )?.Details ?? MdlDetails.NONE;
	}

	private static string FindName( ClientLua lua, LuaEntity entity, int bone )
	{
		return lua.FindModel( entity )?.Bones.ElementAtOrDefault( bone );
	}

	private static int? FindIndex( IReadOnlyList<string> names, string name )
	{
		for ( var i = 0; i < names?.Count; i++ )
		{
			if ( names[i].Equals( name, StringComparison.OrdinalIgnoreCase ) )
				return i;
		}

		return null;
	}

	// returns what a name or a number stands for in a list, or null
	private static (int Index, MdlRange Range)? FindRange( IReadOnlyList<MdlRange> ranges, LuaValue key )
	{
		var index = key.IsNumber ? (int)key.Number : ranges.ToList().FindIndex( range => range.Name.Equals( key.String?.Text, StringComparison.OrdinalIgnoreCase ) );
		return index >= 0 && index < ranges.Count ? (index, ranges[index]) : null;
	}

	// returns what a value lua set is kept under, which is the name if the model is not known
	private static string GetPoseKey( LuaValue key, int? index )
	{
		return $"pose {(index is { } found ? found : key.String?.Text.ToLowerInvariant() ?? key.Number.ToString( System.Globalization.CultureInfo.InvariantCulture ))}";
	}

	private static string[] Name( string property, int count )
	{
		return Enumerable.Range( 0, count ).Select( i => $"{property}.{i:000}" ).ToArray();
	}
}
