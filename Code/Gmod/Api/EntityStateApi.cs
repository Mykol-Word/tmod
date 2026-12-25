using System;
using Vector = System.Numerics.Vector3;

// gmod's functions about what an entity is in the middle of: its flags, thinking, layers of animation and hidden values
public static class EntityStateApi
{
	private const int NOT_SOLID = 4;
	private const string FLAGS = "m_iGModFlags";
	private const int SPAWN_EFFECT = 2;
	private const int PERSISTENT = 4;

	// marks what scripts want to be asked about when something runs into it
	public const string CHECKED = "is_collision_checked";

	// what servers decide, or what has nothing to change here
	private static readonly string[] IGNORED =
	[
		"Activate", "NextThink", "SetVelocity", "SetAbsVelocity", "SetLocalVelocity", "SetLocalAngularVelocity", "SetKeyValue", "SetGroundEntity", "SetEntity",
		"SetTransmitWithParent", "SetShouldServerRagdoll", "EnableCustomCollisions", "CollisionRulesChanged", "StartMotionController", "StopMotionController",
		"AddToMotionController", "RemoveFromMotionController", "MakePhysicsObjectAShadow", "SetUnFreezable", "ForcePlayerDrop", "DispatchTraceAttack", "GibBreakServer",
		"SetPredictable", "SetIK", "SetLOD", "SetLegacyTransform", "UseClientSideAnimation", "InitializeAsClientEntity", "MarkShadowAsDirty", "UpdateShadow", "SetupPhonemeMappings",
		"SetSurroundingBounds", "SetSurroundingBoundsType", "UseTriggerBounds", "SetBoneController", "SetWeaponModel", "SetParentPhysNum", "AlignAngles"
	];

	// questions whose answer is always the same here
	private static readonly (string Name, LuaValue Answer)[] FIXED =
	[
		("GetTransmitWithParent", LuaValue.False), ("GetShouldServerRagdoll", LuaValue.False), ("GetPredictable", LuaValue.False),
		("GetBloodColor", 0), ("GetBrushPlaneCount", 0), ("GetModelContents", 1), ("GetBoneContents", 1), ("GetBoneSurfaceProp", "default"), ("GetBoneController", 0), ("GetParentPhysNum", LuaValue.Nil),
		("BoneHasFlag", LuaValue.True), ("GetFlexType", LuaValue.Nil), ("GetAnimTimeInterval", 0), ("ObjectCaps", 0), ("ViewModelIndex", 0), ("SnatchModelInstance", LuaValue.False), ("GetAnimCount", 0),
		("GetSequenceGroundSpeed", 0), ("GetSequenceMoveDist", 0)
	];

	// what a layer of animation is described by
	private static readonly string[] LAYER_PARTS = ["Sequence", "Cycle", "Weight", "Duration", "PlaybackRate", "BlendIn", "BlendOut"];

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		foreach ( var name in IGNORED )
		{
			api.Add( $"Entity:{name}", call => call.Return() );
		}

		foreach ( var (name, answer) in FIXED )
		{
			api.Add( $"Entity:{name}", call => call.Return( answer ) );
		}

		api.AddGet( "Entity:GetCustomCollisionCheck", entity => EntityApi.GetNumber( entity, CHECKED ) != 0 );
		api.Add( "Entity:SetCustomCollisionCheck", call =>
		{
			call.Entity( 1 ).Set( CHECKED, call[2].IsTrue ? 1.0 : 0.0 );
			return call.Return();
		} );

		AddFlags( lua );
		AddBounds( lua );
		AddLayers( lua );
		AddValues( lua );
	}

	private static void AddFlags( ClientLua lua )
	{
		var api = lua.Api;

		foreach ( var (name, property) in new[] { ("Flags", "m_fFlags"), ("SolidFlags", "m_usSolidFlags"), ("EFlags", "eflags") } )
		{
			api.Add( $"Entity:Add{name}", call => Change( api, call, property, ( old, flags ) => old | flags ) );
			api.Add( $"Entity:Remove{name}", call => Change( api, call, property, ( old, flags ) => old & ~flags ) );
		}

		api.AddGet( "Entity:GetEFlags", entity => EntityApi.GetNumber( entity, "eflags" ) );
		api.Add( "Entity:IsEFlagSet", call => call.Return( ((long)EntityApi.GetNumber( call.Entity( 1 ), "eflags" ) & (long)call.Number( 2 )) != 0 ) );
		api.Add( "Entity:HasSpawnFlags", call => call.Return( ((long)EntityApi.GetNumber( call.Entity( 1 ), "m_spawnflags" ) & (long)call.Number( 2 )) != 0 ) );
		api.Add( "Entity:SetNotSolid", call =>
		{
			var entity = call.Entity( 1 );
			var flags = (long)EntityApi.GetNumber( entity, "m_usSolidFlags" );
			entity.Set( "m_usSolidFlags", (double)(call[2].IsTrue ? flags | NOT_SOLID : flags & ~NOT_SOLID), api.Command );
			return call.Return();
		} );
		api.AddGet( "Entity:GetLifeState", entity => EntityApi.GetNumber( entity, "m_lifeState" ) );
		api.Add( "Entity:SetNextClientThink", call =>
		{
			call.Entity( 1 ).NextThink = call.Number( 2 );
			return call.Return();
		} );

		foreach ( var (name, flag) in new[] { ("Persistent", PERSISTENT), ("SpawnEffect", SPAWN_EFFECT) } )
		{
			api.AddGet( $"Entity:Get{name}", entity => ((int)EntityApi.GetNumber( entity, FLAGS ) & flag) != 0 );
			api.Add( $"Entity:Set{name}", call =>
			{
				var flags = (int)EntityApi.GetNumber( call.Entity( 1 ), FLAGS );
				call.Entity( 1 ).Set( FLAGS, (double)(call[2].IsTrue ? flags | flag : flags & ~flag) );
				return call.Return();
			} );
		}

		api.Add( "Entity:DrawShadow", call =>
		{
			call.Entity( 1 ).HasShadow = call[2].IsNil || call[2].IsTrue;
			return call.Return();
		} );
		api.Add( "Entity:CreateShadow", call =>
		{
			call.Entity( 1 ).HasShadow = true;
			return call.Return();
		} );
		api.Add( "Entity:DestroyShadow", call =>
		{
			call.Entity( 1 ).HasShadow = false;
			return call.Return();
		} );
	}

	// adds how large entities are for drawing and collisions, and where they are as a matrix
	private static void AddBounds( ClientLua lua )
	{
		var api = lua.Api;

		void AddBounds( string name, bool is_world, Action<LuaEntity, (Vector, Vector)> set )
		{
			api.Add( $"Entity:{name}", call =>
			{
				var entity = call.Entity( 1 );
				var margin = call[4].Reference is LuaVector add ? add.Value : Vector.Zero;
				var origin = is_world ? lua.GetPlace( entity ).Position : Vector.Zero;
				set( entity, (call.Vector( 2 ) - margin - origin, call.Vector( 3 ) + margin - origin) );
				return call.Return();
			} );
		}

		AddBounds( "SetRenderBounds", false, ( entity, box ) => entity.RenderBounds = box );
		AddBounds( "SetRenderBoundsWS", true, ( entity, box ) => entity.RenderBounds = box );
		AddBounds( "SetCollisionBounds", false, ( entity, box ) => entity.Bounds = box );
		AddBounds( "SetCollisionBoundsWS", true, ( entity, box ) => entity.Bounds = box );

		api.Add( "Entity:GetRotatedAABB", call =>
		{
			var (forward, left, up) = SourceMath.GetAxes( lua.GetPlace( call.Entity( 1 ) ).Angles );
			var (mins, maxs) = (call.Vector( 2 ), call.Vector( 3 ));
			var half = (maxs - mins) / 2;
			var middle = (mins + maxs) / 2;
			middle = forward * middle.X + left * middle.Y + up * middle.Z;
			var reach = Vector.Abs( forward ) * half.X + Vector.Abs( left ) * half.Y + Vector.Abs( up ) * half.Z;
			return call.Return( VectorApi.Make( api, middle - reach ), VectorApi.Make( api, middle + reach ) );
		} );
		api.Add( "Entity:GetSurroundingBounds", call =>
		{
			var (mins, maxs) = EntityApi.GetWorldBox( lua, call.Entity( 1 ) );
			return call.Return( VectorApi.Make( api, mins ), VectorApi.Make( api, maxs ) );
		} );
		api.Add( "Entity:IsPointInBounds", call =>
		{
			var entity = call.Entity( 1 );
			var (mins, maxs) = EntityApi.GetBounds( lua, entity );
			var point = SourceMath.Unrotate( call.Vector( 2 ) - lua.GetPlace( entity ).Position, lua.GetPlace( entity ).Angles );
			return call.Return( Vector.Clamp( point, mins, maxs ) == point );
		} );

		LuaMatrix Describe( (Vector Position, Vector Angles) place )
		{
			var matrix = new LuaMatrix { Meta = api.GetClass( "VMatrix" ), Translation = place.Position };
			matrix.SetAxes( place.Angles, Vector.One );
			return matrix;
		}

		api.AddGet( "Entity:GetWorldTransformMatrix", entity => Describe( lua.GetPlace( entity ) ) );
		api.AddGet( "Entity:GetParentWorldTransformMatrix", entity => Describe( EntityApi.GetParent( lua, entity ) is { IsValid: true } parent ? lua.GetParentPlace( entity, parent ) : lua.GetPlace( entity ) ) );
		api.AddGet( "Entity:GetNetworkAngles", entity => AngleApi.Make( api, lua.GetPlace( entity ).Angles ) );
		api.Add( "Entity:SetNetworkAngles", call =>
		{
			if ( call.Entity( 1 ) is { Source: null } entity )
				entity.Angles = call.Angle( 2 );

			return call.Return();
		} );
		api.AddGet( "Entity:GetBaseVelocity", entity => VectorApi.Make( api, entity.Source?.GetVector( "m_vecBaseVelocity" ) ?? Vector.Zero ) );
		api.AddGet( "Entity:GetLocalAngularVelocity", _ => AngleApi.Make( api, Vector.Zero ) );
		api.AddGet( "Entity:GetTouchTrace", entity => TraceApi.Describe( lua, lua.GetPlace( entity ).Position, lua.GetPlace( entity ).Position, new TraceHit( 1, Vector.Zero, false, false, null ) ) );
		api.Add( "Entity:GetSequenceMovement", call => call.Return( LuaValue.True, VectorApi.Make( api, Vector.Zero ), AngleApi.Make( api, Vector.Zero ) ) );
		api.AddGet( "Entity:GetSequenceVelocity", _ => VectorApi.Make( api, Vector.Zero ) );
	}

	// adds gestures played over an entity's own animation
	private static void AddLayers( ClientLua lua )
	{
		var api = lua.Api;

		foreach ( var part in LAYER_PARTS )
		{
			api.Add( $"Entity:GetLayer{part}", call => call.Return( EntityApi.GetNumber( call.Entity( 1 ), $"layer {call.Integer( 2 )} {part}" ) ) );
			api.Add( $"Entity:SetLayer{part}", call =>
			{
				call.Entity( 1 ).Set( $"layer {call.Integer( 2 )} {part}", call.Number( 3 ) );
				return call.Return();
			} );
		}

		api.Add( "Entity:IsValidLayer", call => call.Return( call.Entity( 1 ).Numbers.ContainsKey( $"layer {call.Integer( 2 )} Sequence" ) ) );
		api.AddGet( "Entity:GetAnimTime", entity => entity.Numbers.TryGetValue( "anim_time", out var time ) ? time : lua.Time );
		api.AddSet( "Entity:SetAnimTime", "anim_time" );
	}

	// adds what gmod keeps about entities without a function of its own, by the names its engine uses
	private static void AddValues( ClientLua lua )
	{
		var api = lua.Api;

		api.Add( "Entity:GetInternalVariable", call => call.Return( Read( lua, call.Entity( 1 ), call.String( 2 ) ) ) );
		api.AddGet( "Entity:GetSaveTable", entity =>
		{
			var table = new LuaTable();

			foreach ( var name in entity.Source?.Class.Names ?? [] )
			{
				table[name] = Read( lua, entity, name );
			}

			return table;
		} );
		api.Add( "Entity:SetSaveValue", call =>
		{
			var (entity, name) = (call.Entity( 1 ), call.String( 2 ));

			if ( entity.Source is not { } source || source.Class.FindSlot( name ) < 0 )
				return call.Return( LuaValue.False );

			if ( call[3].IsNumber )
				entity.Set( name, call[3].Number );
			else
				entity.Set( name, call[3] );

			return call.Return( LuaValue.True );
		} );
		api.AddGet( "Entity:GetMaterials", entity =>
		{
			var list = new LuaTable();

			foreach ( var name in lua.FindModel( entity )?.Details.Materials ?? [] )
			{
				list.Add( name );
			}

			return list;
		} );

		api.Add( "Entity:GibBreakClient", call =>
		{
			var entity = call.Entity( 1 );
			var (position, angles) = lua.GetPlace( entity );
			var colour = call[3].Table is { } chosen ? SurfaceApi.ReadColour( chosen ) : Paint.Unpack( EntityApi.GetColour( entity ) );
			lua.World.Break( new PieceRequest( lua.GetModel( entity ), position, angles, call.Vector( 2 ) ) { Colour = colour } );
			return call.Return();
		} );
		api.AddGet( "Entity:GetSubModels", _ => new LuaTable() );

		api.Add( "Entity:SetBodyGroups", call =>
		{
			var (entity, choices) = (call.Entity( 1 ), call.String( 2 ));

			// one digit for each group, which goes on with letters after nine
			for ( var i = 0; i < choices.Length; i++ )
			{
				entity.BodyGroups[i] = char.IsAsciiDigit( choices[i] ) ? choices[i] - '0' : char.IsAsciiLetter( choices[i] ) ? char.ToLowerInvariant( choices[i] ) - 'a' + 10 : 0;
			}

			return call.Return();
		} );
		api.Add( "Entity:SetModelName", call =>
		{
			call.Entity( 1 ).Model = call.String( 2 );
			return call.Return();
		} );
		api.Add( "Entity:SetMoveParent", call =>
		{
			call.Entity( 1 ).Parent = call[2].Reference is LuaEntity { IsValid: true } parent && parent != call.Entity( 1 ) ? parent : null;
			return call.Return();
		} );
		api.AddGet( "Entity:GetRagdollOwner", entity => EntityApi.GetHandle( lua, entity, "m_hPlayer" ) );

		foreach ( var name in new[] { "GetNetworkedVarTable", "GetNetworked2VarTable" } )
		{
			var usual = name.Contains( '2' ) ? "GetNW2VarTable" : "GetNWVarTable";
			api.Add( $"Entity:{name}", call => call.Return( lua.Call( api.GetClass( "Entity" )[usual], call[1] ) ) );
		}
	}

	private static int Change( LuaApi api, LuaCall call, string property, Func<long, long, long> change )
	{
		var entity = call.Entity( 1 );
		entity.Set( property, (double)change( (long)EntityApi.GetNumber( entity, property ), (long)call.Number( 2 ) ), api.Command );
		return call.Return();
	}

	// returns one of the values the server sends, as the kind it is
	private static LuaValue Read( ClientLua lua, LuaEntity entity, string name )
	{
		if ( entity.Variables.TryGetValue( name, out var changed ) )
			return changed;

		if ( entity.Numbers.TryGetValue( name, out var number ) )
			return number;

		if ( entity.Source is not { } source || source.Class.FindProperty( name ) is not { } property )
			return LuaValue.Nil;

		return property.Type switch
		{
			PropertyType.Int => name.StartsWith( "m_h" ) ? lua.Entities.FindHandle( source.GetInt( name ) ) : source.GetInt( name ),
			PropertyType.Float => source.GetFloat( name ),
			PropertyType.Vector or PropertyType.VectorXY => name.StartsWith( "m_ang" ) ? AngleApi.Make( lua.Api, source.GetVector( name ) ) : VectorApi.Make( lua.Api, source.GetVector( name ) ),
			PropertyType.String => source.Get( name ).Text ?? "",
			_ => LuaValue.Nil
		};
	}
}
