using System;

// shows gmod's own effects and decals with what s&box ships
public sealed class EffectView : Component
{
	private const string TRACER = "prefabs/effects/default_tracer.prefab";
	private const string MUZZLE = "prefabs/effects/default_muzzleflash.prefab";
	private const string BRASS = "prefabs/effects/default_brasseject.prefab";
	private const string EXPLOSION = "prefabs/engine/explosion_med.prefab";
	private const string EXPLOSION_SOUND = "BaseExplosionEffect.Sound";
	private const string SCORCH = "prefabs/engine/scorch.prefab";
	private const string SPLASH = "prefabs/effects/water/splash_medium.prefab";
	private const string BLOOD_DECAL = "decals/blood/blood_splatter_0";
	private const int BLOOD_DECALS = 4;
	private const int NO_SOUND = 4;
	private const int MAX_EFFECTS = 256;
	private const int MAX_DECALS = 256;
	private const float BRASS_SPEED = 150;
	private const float PROBE = 8;
	private const int BLUE_FLASH = 5;
	private const float SHORTEST_TRACER = 128;
	private const float ENERGY_SECONDS = 0.25f;
	private const float SAME_SHOT = 0.04f;
	private const float DECAL_DEPTH = 8;

	// how much a surface faces up or down to count as a floor or ceiling
	private const float FLOOR = 0.7071f;

	private const float EXPLOSION_MAGNITUDE = 100;
	private const float SPLASH_SCALE = 8;
	private const float MIN_SPLASH = 0.2f;
	private const float MAX_SPLASH = 4;
	private const int RED_BLOOD = 0;
	private const int MACHINE_BLOOD = 3;

	private static readonly Color ALIEN_BLOOD = new( 0.55f, 0.45f, 0.05f );

	private delegate void Shower( EffectView view, in EffectRequest request );

	// what each kind of effect is shown as, by the first of these words in its name
	private static readonly (string Word, Shower Show)[] KINDS =
	{
		("bubble", ShowBubbles),
		("ar2impact", ShowEnergyImpact),
		("tracer", ShowTracer),
		("muzzle", ShowMuzzle),
		("shell", ShowBrass),
		("brass", ShowBrass),
		("blood", ShowBlood),
		("splash", ShowSplash),
		("ripple", Prefab( "splash", 0.1f )),
		("explo", ShowExplosion),
		("megabomb", ShowExplosion),
		("spark", Prefab( "sparks", 0.15f )),
		("stunstick", Prefab( "sparks", 0.1f )),
		("tesla", Prefab( "sparks", 0.2f )),
		("electric", Prefab( "sparks", 0.2f )),
		("cball", Prefab( "sparks", 0.1f )),
		("ricochet", Prefab( "sparks", 0.05f )),
		("smoke", Prefab( "smoke", 1 )),
		("steam", Prefab( "smoke", 1 )),
		("dust", Prefab( "dust", 1 )),
		("impact", ShowImpact)
	};

	private readonly HashSet<string> logged = new();
	private ImpactSounds impacts;
	private (LuaEntity Entity, TimeSince Since) last_flash;
	private readonly Dictionary<string, DecalDefinition> alien_blood = new();
	private readonly Queue<GameObject> effects = new();
	private readonly Queue<GameObject> decals = new();

	public PlayerControl Player { get; set; }
	public SoundView Sounds { get; set; }

	private WorldView World => Player.World;

	protected override void OnStart()
	{
		impacts = new ImpactSounds( World );
	}

	// shows an effect if anything here resembles it
	public void Show( in EffectRequest request )
	{
		var name = request.Name;
		var kind = KINDS.FirstOrDefault( kind => name.Contains( kind.Word, StringComparison.OrdinalIgnoreCase ) ).Show;

		if ( kind is not null )
			kind( this, request );
		else if ( logged.Add( name ) )
			Log.Info( $"effect not supported: {LuaText.FromBytes( name )}" );
	}

	// puts a picture on a surface
	public void Show( in DecalRequest request )
	{
		var target = Find( request.Entity );
		var place = new Transform( request.Position, Rotation.LookAt( -(Vector3)request.Normal, Vector3.Random ) );

		if ( request.Name.Contains( "scorch", StringComparison.OrdinalIgnoreCase ) )
		{
			AddDecal( GameObject.Clone( SCORCH, new CloneConfig { Transform = place, StartEnabled = true } ), target );
			return;
		}

		var is_blood = request.Name.Contains( "blood", StringComparison.OrdinalIgnoreCase );
		var definition = is_blood
			? FindBlood( request.Name )
			: FindPicture( request );

		if ( definition is null )
		{
			if ( !request.IsPartOfMap )
				PlaceMark( request );

			return;
		}

		var holder = new GameObject( true, "decal" ) { WorldTransform = place.WithRotation( FindUpright( request.Normal ) ) };
		var decal = holder.AddComponent<Decal>();
		decal.Decals = [definition];
		decal.Depth = DECAL_DEPTH;
		decal.Transient = true;

		// they turn by chance otherwise, which suits stains only
		if ( !is_blood )
			decal.Rotation = 0;

		decal.ColorTint = (Color)new Color32( request.Colour.Red, request.Colour.Green, request.Colour.Blue, request.Colour.Alpha );
		AddDecal( holder, target );
	}

	// returns how a picture on a surface is turned, which gmod points up on walls and along the y axis on floors
	private static Rotation FindUpright( Vector3 normal )
	{
		return Rotation.LookAt( -normal, MathF.Abs( normal.z ) > FLOOR ? Vector3.Left : Vector3.Up );
	}

	protected override void OnDestroy()
	{
		RemoveDecals();
	}

	// takes all pictures away
	public void RemoveDecals()
	{
		Remove( decals.Where( decal => decal.IsValid() ) );
	}

	// takes the pictures off an entity, returning how many there were
	public int RemoveDecals( LuaEntity entity )
	{
		var target = Find( entity );
		return target.IsValid() ? Remove( decals.Where( decal => decal.IsValid() && decal.Parent == target ) ) : 0;
	}

	// takes away pictures near a place, up to a number of them unless that is 0
	public int RemoveDecals( Vector3 place, float distance, int limit )
	{
		return Remove( decals.Where( decal => decal.IsValid() && decal.WorldPosition.Distance( place ) <= distance ).Take( limit > 0 ? limit : MAX_DECALS ) );
	}

	private static int Remove( IEnumerable<GameObject> removed )
	{
		var all = removed.ToList();

		foreach ( var decal in all )
		{
			decal.Destroy();
		}

		return all.Count;
	}

	// returns where the barrel of a weapon someone holds ends, or null if it is not seen
	public Transform? FindMuzzle( LuaEntity entity )
	{
		if ( entity?.Source is not { } source )
			return null;

		var holder = source.Class.FindSlot( "m_hOwner" ) >= 0 ? World.Find( source.GetInt( "m_hOwner" ) ) : World.FindIndex( source.Index );

		if ( holder is null )
			return null;

		if ( holder.IsLocal && !World.ShowsPlayer )
			return Player.ViewWeapon.GetMuzzle();

		return holder.Character?.GetMuzzle();
	}

	// puts out what is shown for an effect of its own prefab
	private static Shower Prefab( string name, float seconds )
	{
		return ( EffectView view, in EffectRequest request ) =>
		{
			var normal = (Vector3)request.Normal;
			var place = new Transform( request.Origin, normal.IsNearZeroLength ? Rotation.LookAt( Vector3.Up ) : Rotation.LookAt( normal ) );
			view.Add( $"effects/{name}.prefab", place, seconds );
		};
	}

	private static void ShowBubbles( EffectView view, in EffectRequest request )
	{
		var (start, end) = ((Vector3)request.Start, (Vector3)request.Origin);

		// a trail follows a line, the others start on the floor of a box
		Vector3 GetPlace()
		{
			return new Vector3( Game.Random.Float( start.x, end.x ), Game.Random.Float( start.y, end.y ), start.z );
		}

		var is_trail = request.Name == EffectApi.BUBBLE_TRAIL;
		Keep( view.effects, Bubbles.Show( (int)request.Magnitude, (float)request.Radius, (float)request.Scale, is_trail ? () => Vector3.Lerp( start, end, Game.Random.Float() ) : GetPlace ), MAX_EFFECTS );
	}

	private static void ShowBlood( EffectView view, in EffectRequest request )
	{
		var normal = (Vector3)request.Normal;
		var place = new Transform( request.Origin, Rotation.LookAt( normal.IsNearZeroLength ? Vector3.Up : normal ) );
		var blood = view.Add( "effects/blood.prefab", place, 0.2f );

		if ( request.Colour is RED_BLOOD or MACHINE_BLOOD )
			return;

		foreach ( var effect in blood.GetComponentsInChildren<ParticleEffect>( true ) )
		{
			effect.Tint = ALIEN_BLOOD;
		}
	}

	private static void ShowSplash( EffectView view, in EffectRequest request )
	{
		var size = ((float)request.Scale / SPLASH_SCALE).Clamp( MIN_SPLASH, MAX_SPLASH );
		view.Add( SPLASH, new Transform( request.Origin, Rotation.Identity, size ), 1 );
	}

	private static void ShowTracer( EffectView view, in EffectRequest request )
	{
		var start = view.FindMuzzle( request.Entity )?.Position ?? request.Start;
		var end = (Vector3)request.Origin;

		if ( start.Distance( end ) < SHORTEST_TRACER )
			return;

		var tracer = GameObject.Clone( TRACER, new CloneConfig { Transform = new Transform( start, Rotation.LookAt( end - start ) ), StartEnabled = true } );
		tracer.GetComponentInChildren<ITargetedEffect>()?.SetTarget( end );

		if ( EnergyLook.IsTracer( request.Name ) )
			EnergyLook.Tint( tracer );
	}

	private static void ShowMuzzle( EffectView view, in EffectRequest request )
	{
		// shipped weapons already flash by themselves
		if ( view.Player.ViewWeapon.Model.IsValid() && request.Entity?.Source is { } source && source == view.Player.Weapon )
			return;

		// scripts and the animation of the same shot may both ask for one
		if ( request.Entity == view.last_flash.Entity && view.last_flash.Since < SAME_SHOT )
			return;

		view.last_flash = (request.Entity, 0);
		var flash = view.Add( MUZZLE, view.FindMuzzle( request.Entity ) ?? new Transform( request.Origin, Rotation.From( request.Angles.X, request.Angles.Y, request.Angles.Z ) ), 1 );

		if ( request.Flags == BLUE_FLASH )
			EnergyLook.Tint( flash );
	}

	// lights up where a shot of energy ends
	private static void ShowEnergyImpact( EffectView view, in EffectRequest request )
	{
		var glow = view.Add( MUZZLE, new Transform( request.Origin + request.Normal ), 1 );
		EnergyLook.Tint( glow );

		foreach ( var particles in glow.GetComponentsInChildren<ParticleEffect>() )
		{
			particles.Lifetime = ENERGY_SECONDS;
		}
	}

	private static void ShowBrass( EffectView view, in EffectRequest request )
	{
		var turn = Rotation.From( request.Angles.X, request.Angles.Y, request.Angles.Z );
		var brass = view.Add( BRASS, new Transform( request.Origin, turn ), 0 );

		if ( brass.GetComponentInChildren<Rigidbody>() is { } physics )
			physics.Velocity = turn.Forward * BRASS_SPEED;
	}

	private static void ShowExplosion( EffectView view, in EffectRequest request )
	{
		var size = request.Magnitude > 0 ? ((float)request.Magnitude / EXPLOSION_MAGNITUDE).Clamp( 0.3f, 3 ) : 1;
		var explosion = GameObject.Clone( EXPLOSION, new CloneConfig { Transform = new Transform( request.Origin, Rotation.Identity, size ), StartEnabled = false } );

		// the server decides who is hurt
		explosion.GetComponentInChildren<RadiusDamage>( true )?.Destroy();
		explosion.GetComponentInChildren<SoundBoxComponent>( true )?.Destroy();
		explosion.Enabled = true;

		if ( (request.Flags & NO_SOUND) == 0 )
			view.World.Lua.Sounds.Play( new SoundRequest( EXPLOSION_SOUND ) { Position = request.Origin } );

		view.Player.Effects.AddBlast( view.Scene.Camera.WorldPosition.Distance( request.Origin ), size );
	}

	private static void ShowImpact( EffectView view, in EffectRequest request )
	{
		view.PlaceMark( new DecalRequest( request.Name, request.Origin, request.Normal, request.Entity ), request.Start );
		view.impacts.BeginShot();
		view.impacts.Play( view.World.Lua.Surfaces[request.SurfaceProperty], request.Origin );
	}

	// shows what the surface at a place does when a bullet hits it
	private void PlaceMark( in DecalRequest request, Vector3? from = null )
	{
		var position = (Vector3)request.Position;
		var direction = from is { } start && !(position - start).IsNearZeroLength ? (position - start).Normal : -(Vector3)request.Normal;
		var hit = Scene.Trace.Ray( position - direction * PROBE, position + direction * PROBE )
			.UseRenderMeshes( true )
			.IgnoreGameObjectHierarchy( Player.ViewWeapon.GameObject )
			.Run();

		if ( hit.Hit )
			AddImpact( hit, direction );
	}

	// shows what the surface a shot hit does, with a mark that stays until there are too many
	public void AddImpact( in SceneTraceResult hit, Vector3 direction )
	{
		BaseCombatWeapon.ImpactPrefab( hit.GameObject, hit.Surface, hit.EndPosition, hit.Normal, direction );
		var mark = hit.GameObject.Children.LastOrDefault();

		if ( mark?.GetComponentInChildren<Decal>() is not { } decal || decals.Contains( mark ) )
			return;

		// the engine looks at whatever ends by itself all the time, and these are taken away here
		decal.Transient = false;
		mark.GetComponent<TemporaryEffect>()?.Destroy();
		Keep( decals, mark, MAX_DECALS );
	}

	// starts a prefab that ends by itself once it has made particles for some seconds
	private GameObject Add( string path, Transform place, float seconds )
	{
		var effect = GameObject.Clone( path, new CloneConfig { Transform = place, StartEnabled = false } );

		foreach ( var emitter in effect.GetComponentsInChildren<ParticleEmitter>( true ) )
		{
			emitter.Loop = false;
			emitter.Duration = MathF.Min( emitter.Duration.Evaluate( 0, 0 ), seconds );
		}

		var ending = effect.GetComponentInChildren<TemporaryEffect>( true ) ?? effect.AddComponent<TemporaryEffect>();
		ending.DestroyAfterSeconds = MathF.Max( ending.DestroyAfterSeconds, seconds );
		ending.WaitForChildEffects = true;
		effect.Enabled = true;
		Keep( effects, effect, MAX_EFFECTS );
		return effect;
	}

	private void AddDecal( GameObject decal, GameObject target )
	{
		if ( target.IsValid() )
			decal.SetParent( target, true );

		Keep( decals, decal, MAX_DECALS );
	}

	// remembers something, taking away the oldest if there are too many
	private static void Keep( Queue<GameObject> kept, GameObject added, int most )
	{
		kept.Enqueue( added );

		if ( kept.Count > most )
			kept.Dequeue()?.Destroy();
	}

	// returns one of the shipped blood stains, in yellow for creatures whose blood is
	private DecalDefinition FindBlood( string name )
	{
		var path = $"{BLOOD_DECAL}{Game.Random.Int( 1, BLOOD_DECALS )}.decal";
		var stain = ResourceLibrary.Get<DecalDefinition>( path );

		if ( !name.Contains( "yblood", StringComparison.OrdinalIgnoreCase ) && !name.Contains( "yellow", StringComparison.OrdinalIgnoreCase ) )
			return stain;

		if ( alien_blood.TryGetValue( path, out var known ) )
			return known;

		var picture = stain.ColorTexture;
		var pixels = picture.GetPixels().Select( pixel => ALIEN_BLOOD.WithAlpha( pixel.a / 255f ).ToColor32() ).ToArray();
		var yellow = Texture.Create( picture.Width, picture.Height ).WithData( pixels ).WithMips().Finish();
		return alien_blood[path] = new DecalDefinition { ColorTexture = yellow, NormalTexture = stain.NormalTexture, RoughMetalOcclusionTexture = stain.RoughMetalOcclusionTexture, Width = stain.Width, Height = stain.Height };
	}

	// returns the server's picture for a decal, or one of ours that is like it, or null if there is neither
	private DecalDefinition FindPicture( in DecalRequest request )
	{
		if ( !World.Lua.Materials.Has( request.Name ) && StandInOverlays.Find( request.Name ) is { } overlay )
			return new DecalDefinition { ColorTexture = overlay.Picture, Width = overlay.Width, Height = overlay.Height };

		var material = World.Lua.Materials.Find( request.Name );

		if ( material.IsMissing || World.Images.Find( material.Texture ) is not { } texture )
			return null;

		return new DecalDefinition
		{
			ColorTexture = texture,
			Width = request.Width > 0 ? request.Width : texture.Width * GetScale( material ),
			Height = request.Height > 0 ? request.Height : texture.Height * GetScale( material )
		};
	}

	private static float GetScale( LuaMaterial material )
	{
		return material.Values.GetValueOrDefault( "$decalscale" ).TryNumber( out var scale ) ? (float)scale : 1;
	}

	private GameObject Find( LuaEntity entity )
	{
		return entity is { IsValid: true, Index: > 0 } ? World.FindIndex( entity.Index )?.GameObject : null;
	}
}
