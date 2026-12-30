using System;
using Vector = System.Numerics.Vector3;

// what gmod's entity class tells about an entity and changes on this side
public static class EntityApi
{
	private const string SUB_MATERIALS = "m_OverrideSubMaterials";
	private static readonly LuaValue OWNER = "Owner";
	private const int ID = 9;
	private const int NO_DRAW = 32;
	private const int NOT_SOLID = 4;
	private const int ON_GROUND = 1;
	private const int COLOUR_WHITE = -1;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var entities = lua.Entities;
		api.AddClass( "Entity", ID );
		api.AddClass( "Player", ID, "Entity" );
		api.AddClass( "Weapon", ID, "Entity" );
		api.AddClass( "NPC", ID, "Entity" );
		api.AddClass( "NextBot", ID, "Entity" );
		api.AddClass( "Vehicle", ID, "Entity" );
		api.AddClass( "CSEnt", ID, "Entity" );
		lua.Runtime.Globals["NULL"] = entities.Null;

		api.Add( "Global.Entity", call => call.Return( entities.FindIndex( call.Integer( 1 ) ) ) );

		// these work on NULL too
		api.Add( "Entity:IsValid", call => call.Return( call[1].Reference is LuaEntity { IsValid: true } ) );
		api.Add( "Entity:EntIndex", call => call.Return( call.Object<LuaEntity>( 1, "Entity" ).Index ) );
		api.Add( "Entity:GetTable", call => call.Return( call[1].Reference is LuaEntity { IsValid: true } entity ? entity.Table : LuaValue.Nil ) );
		api.Add( "Entity:IsWorld", call => call.Return( call.Object<LuaEntity>( 1, "Entity" ) is { IsValid: true, Index: 0 } ) );

		foreach ( var type in new[] { "Player", "NPC", "Weapon", "Vehicle", "NextBot" } )
		{
			api.Add( $"Entity:Is{type}", call => call.Return( call.Object<LuaEntity>( 1, "Entity" ) is { IsValid: true } entity && Is( api, entity, type ) ) );
		}

		api.Add( "Entity:__tostring", call => call.Return( Describe( lua, call.Object<LuaEntity>( 1, "Entity" ) ) ) );
		api.Add( "Entity:__eq", call => call.Return( call[1].Reference is LuaEntity a && call[2].Reference is LuaEntity b && (a == b || !a.IsValid && !b.IsValid) ) );
		api.Add( "Entity:__concat", call => call.Return( call.Runtime.ToText( call[1] ) + call.Runtime.ToText( call[2] ) ) );

		foreach ( var type in new[] { "Entity", "Player", "Weapon", "NPC", "NextBot", "Vehicle", "CSEnt" } )
		{
			api.Add( $"{type}:__newindex", SetKey );
			api.Add( $"{type}:__tostring", call => call.Return( Describe( lua, call.Object<LuaEntity>( 1, "Entity" ) ) ) );
			api.GetClass( type )["__eq"] = api.GetClass( "Entity" )["__eq"];
		}

		// gmod's scripts look up what these keep only for entities, players and weapons
		var call_reader = api.Runtime.MakeGetter( ( thread, in target, in key ) => ReadKey( api, thread, target, key ) );

		foreach ( var type in new[] { "NPC", "NextBot", "Vehicle", "CSEnt" } )
		{
			api.GetClass( type )["__index"] = call_reader;
		}

		void Get( string name, Func<LuaEntity, LuaValue> get )
		{
			api.AddGet( $"Entity:{name}", get );
		}

		void AddNumber( string name, string property, bool is_whole = true, double standard = 0 )
		{
			api.AddNumber( "Entity", name, property, is_whole, standard );
		}

		Get( "GetClass", entity => entity.ClassName );
		Get( "IsRagdoll", entity => entity.ClassName is "prop_ragdoll" or "class C_ClientRagdoll" or "class C_HL2MPRagdoll" );
		Get( "IsScripted", entity => !entity.Table["ClassName"].IsNil );
		Get( "IsDormant", entity => entity.Source is { IsVisible: false } );
		Get( "IsMarkedForDeletion", entity => LuaValue.False );
		api.Add( "CSEnt:Remove", call =>
		{
			lua.Entities.Remove( call.Entity( 1 ) );
			return call.Return();
		} );
		Get( "Remove", entity =>
		{
			entities.Remove( entity );
			return default;
		} );
		api.Add( "Entity:SetTable", call =>
		{
			call.Entity( 1 ).Table = call.Table( 2 );
			return call.Return();
		} );

		AddPlaces( lua, Get );
		AddLooks( lua, Get, AddNumber );

		Get( "Health", entity => GetNumber( entity, "m_iHealth" ) );
		api.AddSet( "Entity:SetHealth", "m_iHealth" );
		AddNumber( "MaxHealth", "m_iMaxHealth" );
		Get( "Alive", entity => GetNumber( entity, "m_lifeState" ) == 0 );
		AddNumber( "CollisionGroup", "m_CollisionGroup" );
		AddNumber( "Solid", "m_nSolidType" );
		AddNumber( "SolidFlags", "m_usSolidFlags" );
		AddNumber( "MoveType", "movetype" );
		AddNumber( "MoveCollide", "movecollide" );
		AddNumber( "Elasticity", "m_flElasticity", false, 1 );
		AddNumber( "Friction", "m_flFriction", false, 1 );
		AddNumber( "Gravity", "m_flGravity", false );
		AddNumber( "SpawnFlags", "m_spawnflags" );
		AddNumber( "CreationTime", "m_CreationTime", false );
		AddNumber( "CreationID", "m_iCreationID" );
		AddNumber( "HitboxSet", "m_nHitboxSet" );
		Get( "MapCreationID", entity => GetNumber( entity, "m_iMapCreatedID" ) );
		Get( "CreatedByMap", entity => GetNumber( entity, "m_iMapCreatedID" ) > 0 );
		Get( "GetFlags", entity => GetFlags( lua, entity ) );
		api.Add( "Entity:IsFlagSet", call => call.Return( (GetFlags( lua, call.Entity( 1 ) ) & (long)call.Number( 2 )) != 0 ) );
		Get( "GetEffects", entity => GetNumber( entity, "m_fEffects" ) );
		api.Add( "Entity:IsEffectActive", call => call.Return( ((long)GetNumber( call.Entity( 1 ), "m_fEffects" ) & (long)call.Number( 2 )) != 0 ) );
		api.Add( "Entity:AddEffects", call => ChangeFlags( call, "m_fEffects", ( old, flags ) => old | flags ) );
		api.Add( "Entity:RemoveEffects", call => ChangeFlags( call, "m_fEffects", ( old, flags ) => old & ~flags ) );
		Get( "IsOnGround", entity => (GetFlags( lua, entity ) & ON_GROUND) != 0 );
		Get( "OnGround", entity => (GetFlags( lua, entity ) & ON_GROUND) != 0 );
		Get( "IsOnFire", entity => GetNumber( entity, "m_bOnFire" ) != 0 );
		Get( "IsSolid", entity => GetNumber( entity, "m_nSolidType" ) != 0 && ((long)GetNumber( entity, "m_usSolidFlags" ) & NOT_SOLID) == 0 );
		Get( "WaterLevel", entity => GetNumber( entity, "m_nWaterLevel" ) );
		Get( "GetGroundEntity", entity => GetHandle( lua, entity, "m_hGroundEntity" ) );
		Get( "GetOwner", entity => GetOwner( lua, entity ) );
		api.Add( "Entity:SetOwner", call =>
		{
			call.Entity( 1 ).Set( "m_hOwnerEntity", call[2] );
			return call.Return();
		} );
		Get( "GetName", entity => "" );
	}

	// adds where an entity is, relative to what, and how large
	private static void AddPlaces( ClientLua lua, Action<string, Func<LuaEntity, LuaValue>> get )
	{
		var api = lua.Api;

		LuaValue Point( Vector value )
		{
			return VectorApi.Make( api, value );
		}

		LuaValue Turn( Vector value )
		{
			return AngleApi.Make( api, value );
		}

		get( "GetPos", entity => Point( lua.GetPlace( entity ).Position ) );
		get( "GetNetworkOrigin", entity => Point( entity.Source?.GetVector( "m_vecOrigin" ) ?? lua.GetPlace( entity ).Position ) );
		get( "GetAngles", entity => Turn( lua.GetPlace( entity ).Angles ) );
		get( "GetRenderOrigin", entity => entity.Position is { } position ? Point( position ) : default );
		get( "GetRenderAngles", entity => entity.Angles is { } angles ? Turn( angles ) : default );
		get( "GetForward", entity => Point( SourceMath.GetAxes( lua.GetPlace( entity ).Angles ).Forward ) );
		get( "GetRight", entity => Point( -SourceMath.GetAxes( lua.GetPlace( entity ).Angles ).Left ) );
		get( "GetUp", entity => Point( SourceMath.GetAxes( lua.GetPlace( entity ).Angles ).Up ) );
		get( "GetVelocity", entity => Point( entity.Source is null ? default : lua.World.GetVelocity( entity.Source ) ) );
		get( "GetAbsVelocity", entity => Point( entity.Source is null ? default : lua.World.GetVelocity( entity.Source ) ) );
		get( "EyePos", entity => Point( lua.GetEyes( entity ).Position ) );
		get( "EyeAngles", entity => Turn( lua.GetEyes( entity ).Angles ) );
		get( "GetParent", entity => GetParent( lua, entity ) );
		get( "GetMoveParent", entity => GetParent( lua, entity ) );
		get( "GetParentAttachment", entity => GetNumber( entity, "m_iParentAttachment" ) );
		get( "GetLocalPos", entity => Point( ToLocal( lua, entity ).Position ) );
		get( "GetLocalAngles", entity => Turn( ToLocal( lua, entity ).Angles ) );
		get( "GetChildren", entity =>
		{
			var list = new LuaTable();

			foreach ( var other in lua.Entities.All.Where( other => other != entity && GetParent( lua, other ) == entity ) )
			{
				list.Add( other );
			}

			return list;
		} );

		foreach ( var name in new[] { "SetPos", "SetRenderOrigin", "SetNetworkOrigin", "SetLocalPos" } )
		{
			var is_local = name == "SetLocalPos";
			api.Add( $"Entity:{name}", call =>
			{
				var entity = call.Entity( 1 );

				if ( entity.Source is null || name == "SetRenderOrigin" )
					entity.Position = call[2].IsNil ? null : !is_local && FindHolder( entity ) is { } parent ? ToLocal( lua.GetParentPlace( entity, parent ), (call.Vector( 2 ), Vector.Zero) ).Position : call.Vector( 2 );

				return call.Return();
			} );
		}

		foreach ( var name in new[] { "SetAngles", "SetRenderAngles", "SetLocalAngles" } )
		{
			api.Add( $"Entity:{name}", call =>
			{
				var entity = call.Entity( 1 );

				if ( entity.Source is null || name == "SetRenderAngles" )
					entity.Angles = call[2].IsNil ? null : name != "SetLocalAngles" && FindHolder( entity ) is { } parent ? ToLocal( lua.GetParentPlace( entity, parent ), (Vector.Zero, call.Angle( 2 )) ).Angles : call.Angle( 2 );

				return call.Return();
			} );
		}

		api.Add( "Entity:SetAttachment", call =>
		{
			call.Entity( 1 ).Parent = call.Entity( 2 );
			call.Entity( 1 ).Set( "m_iParentAttachment", (double)call.Integer( 3 ) );
			return call.Return();
		} );
		api.Add( "Entity:SetParent", call =>
		{
			var entity = call.Entity( 1 );
			var parent = call[2].Reference is LuaEntity { IsValid: true } found && found != entity && !IsOn( found, entity ) ? found : null;
			var place = lua.GetPlace( entity );
			entity.Parent = parent;
			entity.Set( "m_iParentAttachment", (double)call.Integer( 3, 0 ) );

			if ( entity.Source is null )
				(entity.Position, entity.Angles) = parent is null ? place : ToLocal( lua.GetParentPlace( entity, parent ), place );

			return call.Return();
		} );

		api.Add( "Entity:LocalToWorld", call =>
		{
			var (position, angles) = lua.GetPlace( call.Entity( 1 ) );
			return call.Return( Point( SourceMath.Rotate( call.Vector( 2 ), angles ) + position ) );
		} );
		api.Add( "Entity:WorldToLocal", call =>
		{
			var (position, angles) = lua.GetPlace( call.Entity( 1 ) );
			return call.Return( Point( SourceMath.Unrotate( call.Vector( 2 ) - position, angles ) ) );
		} );
		api.Add( "Entity:LocalToWorldAngles", call => call.Return( Turn( SourceMath.Combine( lua.GetPlace( call.Entity( 1 ) ).Angles, call.Angle( 2 ) ) ) ) );
		api.Add( "Entity:WorldToLocalAngles", call => call.Return( Turn( SourceMath.Separate( lua.GetPlace( call.Entity( 1 ) ).Angles, call.Angle( 2 ) ) ) ) );

		get( "OBBMins", entity => Point( GetBounds( lua, entity ).Mins ) );
		get( "OBBMaxs", entity => Point( GetBounds( lua, entity ).Maxs ) );
		get( "OBBCenter", entity => Point( (GetBounds( lua, entity ).Mins + GetBounds( lua, entity ).Maxs) / 2 ) );
		get( "BoundingRadius", entity => Vector.Distance( GetBounds( lua, entity ).Mins, GetBounds( lua, entity ).Maxs ) / 2 );
		get( "GetModelRadius", entity => Vector.Distance( GetBounds( lua, entity ).Mins, GetBounds( lua, entity ).Maxs ) / 2 );
		get( "WorldSpaceCenter", entity =>
		{
			var (mins, maxs) = GetBounds( lua, entity );
			var (position, angles) = lua.GetPlace( entity );
			return Point( position + SourceMath.Rotate( (mins + maxs) / 2, angles ) );
		} );

		foreach ( var name in new[] { "GetCollisionBounds", "GetModelBounds", "GetModelRenderBounds", "GetRenderBounds" } )
		{
			api.Add( $"Entity:{name}", call =>
			{
				var entity = call.Entity( 1 );
				var (mins, maxs) = name == "GetRenderBounds" && entity.RenderBounds is { } seen ? seen : GetBounds( lua, entity );
				return call.Return( Point( mins ), Point( maxs ) );
			} );
		}

		api.Add( "Entity:WorldSpaceAABB", call =>
		{
			var (mins, maxs) = GetWorldBox( lua, call.Entity( 1 ) );
			return call.Return( Point( mins ), Point( maxs ) );
		} );
		api.Add( "Entity:NearestPoint", call =>
		{
			var (mins, maxs) = GetBounds( lua, call.Entity( 1 ) );
			var (position, angles) = lua.GetPlace( call.Entity( 1 ) );
			return call.Return( Point( position + SourceMath.Rotate( Vector.Clamp( SourceMath.Unrotate( call.Vector( 2 ) - position, angles ), mins, maxs ), angles ) ) );
		} );
	}

	// adds the model an entity has and how it is drawn
	private static void AddLooks( ClientLua lua, Action<string, Func<LuaEntity, LuaValue>> get, AddNumberPair add_number )
	{
		var api = lua.Api;

		get( "GetModel", entity => lua.GetModel( entity ) is { Length: > 0 } model ? model : LuaValue.Nil );
		api.Add( "Entity:SetModel", call =>
		{
			call.Entity( 1 ).Model = call.String( 2 );
			return call.Return();
		} );
		add_number( "Skin", "m_nSkin" );
		add_number( "ModelScale", "m_flModelScale", false, 1 );
		add_number( "RenderMode", "m_nRenderMode" );
		add_number( "RenderFX", "m_nRenderFX" );
		get( "GetSequence", entity => GetNumber( entity, "m_nSequence" ) );
		add_number( "Cycle", "m_flCycle", false );
		add_number( "PlaybackRate", "m_flPlaybackRate", false, 1 );
		add_number( "RenderGroup", "render_group", true, 7 );
		get( "SkinCount", entity => lua.FindModel( entity )?.SkinCount ?? 1 );
		get( "GetNoDraw", entity => IsUndrawn( entity ) );
		api.Add( "Entity:SetNoDraw", call =>
		{
			call.Entity( 1 ).IsHidden = call[2].IsTrue;
			return call.Return();
		} );

		api.Add( "Entity:GetColor4Part", call =>
		{
			var colour = GetColour( call.Entity( 1 ) );
			return call.Return( [colour & 255, colour >> 8 & 255, colour >> 16 & 255, colour >> 24] );
		} );
		api.Add( "Entity:SetColor4Part", call =>
		{
			call.Entity( 1 ).Colour = (uint)(call.Integer( 2 ) & 255 | (call.Integer( 3 ) & 255) << 8 | (call.Integer( 4 ) & 255) << 16 | (call.Integer( 5 ) & 255) << 24);
			return call.Return();
		} );

		get( "GetMaterial", entity => GetMaterial( lua, entity ) );
		api.Add( "Entity:SetMaterial", call =>
		{
			call.Entity( 1 ).Material = call.String( 2, "" );
			return call.Return();
		} );
		api.Add( "Entity:GetSubMaterial", call => call.Return( GetSubMaterial( lua, call.Entity( 1 ), call.Integer( 2 ) ) ) );
		api.Add( "Entity:SetSubMaterial", call =>
		{
			if ( call[2].IsNil )
				call.Entity( 1 ).SubMaterials.Clear();
			else
				call.Entity( 1 ).SubMaterials[call.Integer( 2 )] = call.String( 3, "" );

			return call.Return();
		} );

		api.Add( "Entity:LookupAttachment", call =>
		{
			var index = lua.FindModel( call.Entity( 1 ) )?.Attachments.ToList().FindIndex( name => name.Equals( call.String( 2 ), StringComparison.OrdinalIgnoreCase ) ) ?? -1;
			return call.Return( index < 0 ? -1 : index + 1 );
		} );
		get( "GetAttachments", entity =>
		{
			var list = new LuaTable();

			foreach ( var name in lua.FindModel( entity )?.Attachments ?? [] )
			{
				list.Add( new LuaTable { ["id"] = list.Length + 1, ["name"] = name } );
			}

			return list;
		} );
		api.Add( "Entity:GetAttachment", call =>
		{
			var entity = call.Entity( 1 );
			var name = lua.FindModel( entity )?.Attachments.ElementAtOrDefault( call.Integer( 2 ) - 1 );

			if ( name is null || lua.World.GetAttachment( entity, name ) is not { } place )
				return call.Return();

			return call.Return( new LuaTable { ["Pos"] = VectorApi.Make( api, place.Position ), ["Ang"] = AngleApi.Make( api, place.Angles ), ["Bone"] = 0 } );
		} );

		get( "GetNumBodyGroups", entity => lua.FindModel( entity )?.BodyGroups.Count ?? 0 );
		api.Add( "Entity:GetBodygroupName", call => call.Return( lua.FindModel( call.Entity( 1 ) )?.BodyGroups.ElementAtOrDefault( call.Integer( 2 ) ).Name ?? "" ) );
		api.Add( "Entity:GetBodygroupCount", call => call.Return( lua.FindModel( call.Entity( 1 ) )?.BodyGroups.ElementAtOrDefault( call.Integer( 2 ) ).Count ?? 0 ) );
		api.Add( "Entity:GetBodygroup", call => call.Return( GetBodyGroup( lua, call.Entity( 1 ), call.Integer( 2 ) ) ) );
		api.Add( "Entity:SetBodygroup", call =>
		{
			call.Entity( 1 ).BodyGroups[call.Integer( 2 )] = call.Integer( 3 );
			return call.Return();
		} );
		api.Add( "Entity:FindBodygroupByName", call => call.Return( lua.FindModel( call.Entity( 1 ) )?.BodyGroups.ToList().FindIndex( group => group.Name.Equals( call.String( 2 ), StringComparison.OrdinalIgnoreCase ) ) ?? -1 ) );
		get( "GetBodyGroups", entity =>
		{
			var list = new LuaTable();

			foreach ( var (name, count) in lua.FindModel( entity )?.BodyGroups ?? [] )
			{
				var models = new LuaTable();

				for ( var i = 0; i < count; i++ )
				{
					models.Set( i, $"{name}{i}" );
				}

				list.Add( new LuaTable { ["id"] = list.Length, ["name"] = name, ["num"] = count, ["submodels"] = models } );
			}

			return list;
		} );
	}

	private delegate void AddNumberPair( string name, string property, bool is_whole = true, double standard = 0 );

	// adds a function that only tells something about the entity it is called on
	public static void AddGet( this LuaApi api, string address, Func<LuaEntity, LuaValue> get )
	{
		api.Add( address, call => call.Return( get( call.Entity( 1 ) ) ) );
	}

	// adds a function that changes a networked number on this side
	public static void AddSet( this LuaApi api, string address, string property )
	{
		api.Add( address, call =>
		{
			call.Entity( 1 ).Set( property, call[2].IsNumber ? call[2].Number : call[2].IsTrue ? 1 : 0, api.Command );
			return call.Return();
		} );
	}

	// adds functions that read a networked number and change it on this side
	public static void AddNumber( this LuaApi api, string type, string name, string property, bool is_whole = true, double standard = 0 )
	{
		api.AddGet( $"{type}:Get{name}", entity => GetNumber( entity, property, is_whole, standard ) );
		api.AddSet( $"{type}:Set{name}", property );
	}

	// adds functions that read a networked vector and change it on this side
	public static void AddVector( this LuaApi api, string type, string name, string property )
	{
		api.AddGet( $"{type}:Get{name}", entity => entity.Variables.TryGetValue( property, out var changed ) ? changed : VectorApi.Make( api, entity.Source?.GetVector( property ) ?? default ) );
		api.Add( $"{type}:Set{name}", call =>
		{
			call.Entity( 1 ).Set( property, VectorApi.Make( api, call.Vector( 2 ) ), api.Command );
			return call.Return();
		} );
	}

	// returns the entity lua knows by its class, or throws as gmod does for NULL
	public static LuaEntity Entity( this LuaCall call, int index )
	{
		var entity = call[index].Reference as LuaEntity ?? throw call.Expected( index, "Entity" );
		return entity.IsValid ? entity : throw new LuaException( (LuaValue)"Tried to use a NULL entity!" );
	}

	// returns a networked number, or what lua changed it to
	public static double GetNumber( LuaEntity entity, string property, bool is_whole = true, double standard = 0 )
	{
		if ( entity.Numbers.TryGetValue( property, out var changed ) )
			return changed;

		if ( entity.Source is not { } source || source.Class.FindSlot( property ) < 0 )
			return standard;

		return is_whole ? source.GetInt( property ) : (double)source.GetFloat( property );
	}

	// returns an entity's flags as of the player's latest command, or as scripts changed them
	public static int GetFlags( ClientLua lua, LuaEntity entity )
	{
		var flags = (int)GetNumber( entity, "m_fFlags" );
		return entity.Numbers.ContainsKey( "m_fFlags" ) || entity != lua.LocalPlayer ? flags : lua.World.ForeseeFlags( flags );
	}

	// returns the colour an entity is tinted with, with red in the lowest byte
	public static uint GetColour( LuaEntity entity )
	{
		return entity.Colour ?? (uint)(int)GetNumber( entity, "m_clrRender", true, COLOUR_WHITE );
	}

	// returns the material shown over all of an entity's own, or an empty name
	public static string GetMaterial( ClientLua lua, LuaEntity entity )
	{
		return entity.Material ?? lua.Client.GetMaterialName( entity.Source?.GetInt( "m_OverrideMaterial" ) ?? 0 );
	}

	// returns the material shown over one of an entity's own, or an empty name
	public static string GetSubMaterial( ClientLua lua, LuaEntity entity, int index )
	{
		if ( entity.SubMaterials.TryGetValue( index, out var changed ) )
			return changed;

		return entity.Source?.Get( SUB_MATERIALS ).Object is PropertyValue[] sent && index >= 0 && index < sent.Length ? lua.Client.GetMaterialName( sent[index].Int ) : "";
	}

	// returns whose an entity is, which weapons and view models say in a way of their own, or NULL
	public static LuaEntity GetOwner( ClientLua lua, LuaEntity entity )
	{
		return GetHandle( lua, entity, "m_hOwner" ) is { IsValid: true } owner ? owner : GetHandle( lua, entity, "m_hOwnerEntity" );
	}

	// returns the entity a networked handle points at, or NULL
	public static LuaEntity GetHandle( ClientLua lua, LuaEntity entity, string property )
	{
		if ( entity.Variables.TryGetValue( property, out var changed ) )
			return changed.Reference as LuaEntity ?? lua.Entities.Null;

		return entity.Source is { } source && source.Class.FindSlot( property ) >= 0 ? lua.Entities.FindHandle( source.GetInt( property ) ) : lua.Entities.Null;
	}

	// returns the corners of an entity's box in its own space
	public static (Vector Mins, Vector Maxs) GetBounds( ClientLua lua, LuaEntity entity )
	{
		if ( entity.Bounds is { } set )
			return set;

		if ( entity.Source is { } source && entity.Model is null )
			return (source.GetVector( "m_vecMins" ), source.GetVector( "m_vecMaxs" ));

		return lua.FindModel( entity ) is { } model ? (model.Mins, model.Maxs) : (Vector.Zero, Vector.Zero);
	}

	// returns the corners of the upright box around an entity as it is turned
	public static (Vector Mins, Vector Maxs) GetWorldBox( ClientLua lua, LuaEntity entity )
	{
		var (position, angles) = lua.GetPlace( entity );
		var can_keep = entity.Source is not null && entity.Bounds is null && entity.Model is null;

		if ( can_keep && entity.KnownBox is { } known && known.Version == entity.Source.Version && known.Position == position && known.Angles == angles )
			return (known.Mins, known.Maxs);

		var (mins, maxs) = GetBounds( lua, entity );
		var (forward, left, up) = SourceMath.GetAxes( angles );
		var middle = position + SourceMath.Rotate( (mins + maxs) / 2, angles );
		var half = (maxs - mins) / 2;
		var reach = Vector.Abs( forward ) * half.X + Vector.Abs( left ) * half.Y + Vector.Abs( up ) * half.Z;

		if ( can_keep )
			entity.KnownBox = (entity.Source.Version, position, angles, middle - reach, middle + reach);

		return (middle - reach, middle + reach);
	}

	private static bool Is( LuaApi api, LuaEntity entity, string type )
	{
		return entity.Meta == api.GetClass( type );
	}

	private static string Describe( ClientLua lua, LuaEntity entity )
	{
		if ( !entity.IsValid )
			return "[NULL Entity]";

		if ( entity.Source is { } source && Is( lua.Api, entity, "Player" ) )
			return $"Player [{entity.Index}][{lua.Client.GetPlayer( source.Index )?.Name}]";

		return $"{(entity.Kind == "CSEnt" ? "Entity" : entity.Kind)} [{entity.Index}][{entity.ClassName}]";
	}

	// puts the lookups gmod's own scripts have just given entities, players and weapons in the game's own code, which finds the same much sooner
	public static void TakeOverLookups( ClientLua lua )
	{
		var getter = lua.Runtime.MakeGetter( ( thread, in target, in key ) =>
		{
			var value = ReadKey( lua.Api, thread, target, key );
			return value.IsNil && key.Equals( OWNER ) && target.Reference is LuaEntity entity && entity.Kind != "Player" ? GetOwner( lua, entity ) : value;
		} );

		foreach ( var type in new[] { "Entity", "Player", "Weapon" } )
		{
			lua.Api.GetClass( type )["__index"] = getter;
		}
	}

	// returns what an entity's class or its own table has under a key
	private static LuaValue ReadKey( LuaApi api, LuaThread thread, in LuaValue target, in LuaValue key )
	{
		if ( target.Reference is not LuaEntity entity )
			throw new LuaException( $"attempt to index a {target.TypeName} value as an entity" );

		var member = api.Find( entity.Meta, key );

		if ( !member.IsNil || !entity.IsValid )
			return member;

		return entity.Table.Meta is null ? entity.Table.Get( key ) : thread.Index( entity.Table, key );
	}

	private static int SetKey( LuaCall call )
	{
		// gmod ignores what is stored on NULL
		if ( call.Object<LuaEntity>( 1, "Entity" ) is { IsValid: true } entity )
			entity.Table.Set( call[2], call[3] );

		return call.Return();
	}

	private static int ChangeFlags( LuaCall call, string property, Func<long, long, long> change )
	{
		var entity = call.Entity( 1 );
		entity.Set( property, (double)change( (long)GetNumber( entity, property ), (long)call.Number( 2 ) ) );
		return call.Return();
	}

	// returns true if an entity is not to be drawn at all
	public static bool IsUndrawn( LuaEntity entity )
	{
		return entity.IsHidden || ((long)GetNumber( entity, "m_fEffects" ) & NO_DRAW) != 0;
	}

	// returns what an entity is on, or NULL
	public static LuaEntity GetParent( ClientLua lua, LuaEntity entity )
	{
		return entity.Parent ?? GetHandle( lua, entity, "moveparent" );
	}

	private static (Vector Position, Vector Angles) ToLocal( ClientLua lua, LuaEntity entity )
	{
		var parent = GetParent( lua, entity );
		return parent.IsValid ? ToLocal( lua.GetParentPlace( entity, parent ), lua.GetPlace( entity ) ) : lua.GetPlace( entity );
	}

	// returns a place in the world as seen from another
	private static (Vector Position, Vector Angles) ToLocal( (Vector Position, Vector Angles) outer, (Vector Position, Vector Angles) place )
	{
		return (SourceMath.Unrotate( place.Position - outer.Position, outer.Angles ), SourceMath.Separate( outer.Angles, place.Angles ));
	}

	// returns what an entity only this client has is on, or null
	private static LuaEntity FindHolder( LuaEntity entity )
	{
		return entity.Source is null && entity.Parent is { IsValid: true } parent ? parent : null;
	}

	// returns true if an entity is on another, directly or not
	private static bool IsOn( LuaEntity entity, LuaEntity other )
	{
		for ( var parent = entity.Parent; parent is not null; parent = parent.Parent )
		{
			if ( parent == other )
				return true;
		}

		return false;
	}

	// returns which variant of a part is shown, all of which are kept in one number
	private static int GetBodyGroup( ClientLua lua, LuaEntity entity, int group )
	{
		if ( entity.BodyGroups.TryGetValue( group, out var changed ) )
			return changed;

		var body = (int)GetNumber( entity, "m_nBody" );
		var groups = lua.FindModel( entity )?.BodyGroups;

		if ( groups is null || group < 0 || group >= groups.Count )
			return 0;

		foreach ( var (_, count) in groups.Take( group ) )
		{
			body /= Math.Max( count, 1 );
		}

		return body % Math.Max( groups[group].Count, 1 );
	}
}
