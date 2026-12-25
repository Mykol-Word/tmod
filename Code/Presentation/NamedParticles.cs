using System;

// fire, smoke or sparks shown for one of gmod's particle systems
public sealed class NamedParticles : IGameParticles
{
	private const float LAST_SECONDS = 12;

	// what systems that go on are shown as, by the first of these words in their name, where nothing means they are over at once
	private static readonly (string Word, string Prefab)[] KINDS =
	{
		("explo", null),
		("burst", null),
		("muzzle", null),
		("impact", null),
		("tracer", null),
		("splash", null),
		("puff", null),
		("smoke", "particles/smoke.prefab"),
		("steam", "particles/smoke.prefab"),
		("fire", "particles/fire.prefab"),
		("flame", "particles/fire.prefab"),
		("burn", "particles/fire.prefab"),
		("torch", "particles/fire.prefab"),
		("spark", "particles/sparks_sparse.prefab"),
		("electri", "particles/sparks_sparse.prefab")
	};

	private readonly GameObject holder;
	private readonly List<ParticleEffect> effects;
	private readonly List<ParticleEmitter> emitters;

	public bool IsRunning => holder.IsValid();

	public bool IsHidden
	{
		get => holder.IsValid() && !holder.Enabled;
		set => holder.Enabled = !value;
	}

	public bool IsPaused
	{
		get => effects.All( effect => effect.TimeScale == 0 );
		set
		{
			foreach ( var effect in effects )
			{
				effect.TimeScale = value ? 0 : 1;
			}
		}
	}

	private NamedParticles( string prefab, GameObject root )
	{
		holder = GameObject.Clone( prefab, new CloneConfig { Parent = root, StartEnabled = false } );
		effects = holder.GetComponentsInChildren<ParticleEffect>( true ).ToList();
		emitters = holder.GetComponentsInChildren<ParticleEmitter>( true ).ToList();

		foreach ( var emitter in emitters )
		{
			emitter.Loop = true;
		}

		foreach ( var ending in holder.GetComponentsInChildren<TemporaryEffect>( true ).ToList() )
		{
			ending.Destroy();
		}

		holder.Enabled = true;
	}

	// starts what resembles a system, or returns null if it is over at once or nothing does
	public static NamedParticles Start( string name, GameObject root )
	{
		var prefab = KINDS.FirstOrDefault( kind => name.Contains( kind.Word, StringComparison.OrdinalIgnoreCase ) ).Prefab;
		return prefab is null ? null : new NamedParticles( prefab, root );
	}

	public void Place( System.Numerics.Vector3 position, System.Numerics.Vector3 angles, float scale )
	{
		if ( holder.IsValid() )
			holder.WorldTransform = new Transform( position, Rotation.Identity, scale );
	}

	public void SetPoint( int number, System.Numerics.Vector3 position, System.Numerics.Vector3 angles, (System.Numerics.Vector3 Mins, System.Numerics.Vector3 Maxs) bounds = default )
	{
	}

	public void Paint( Paint colour )
	{
		foreach ( var effect in effects )
		{
			effect.Tint = new Color32( colour.Red, colour.Green, colour.Blue, colour.Alpha );
		}
	}

	public void Stop( bool at_once )
	{
		if ( !holder.IsValid() )
			return;

		if ( at_once )
		{
			holder.Destroy();
			return;
		}

		foreach ( var emitter in emitters )
		{
			emitter.Enabled = false;
		}

		var ending = holder.GetOrAddComponent<TemporaryEffect>();
		ending.DestroyAfterSeconds = LAST_SECONDS;
	}
}
