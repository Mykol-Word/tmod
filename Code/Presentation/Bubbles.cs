using System;

// air rising through water
public static class Bubbles
{
	private const string PICTURE = "ui/gmod/sprites/bubble.png";
	private const int MAX_BUBBLES = 500;
	private const float LEAST_RISE = 80;
	private const float MOST_RISE = 140;
	private const float LEAST_SIZE = 1.5f;
	private const float MOST_SIZE = 4;
	private const float SHARE_SEEN = 0.9f;
	private const float LONGEST = 30;

	// puts bubbles where a function says, which rise by a height while drifting to a side
	public static GameObject Show( int count, float height, float drift, Func<Vector3> get_place )
	{
		var holder = new GameObject( true, "bubbles" );
		var renderer = holder.AddComponent<ParticleSpriteRenderer>();
		renderer.Sprite = Sprite.FromTexture( Texture.Load( PICTURE ) );
		renderer.Lighting = true;

		var effect = holder.GetOrAddComponent<ParticleEffect>();
		effect.MaxParticles = MAX_BUBBLES;
		effect.ApplyAlpha = true;
		effect.Alpha = SHARE_SEEN;
		effect.ApplyShape = false;
		effect.Lifetime = LONGEST;
		var ends = new Dictionary<Particle, float>();

		for ( var i = 0; i < Math.Min( count, MAX_BUBBLES ); i++ )
		{
			var bubble = effect.Emit( get_place(), 0 );
			var rise = Game.Random.Float( LEAST_RISE, MOST_RISE );
			var life = (height / rise).Clamp( 0, LONGEST );
			bubble.Velocity = (Vector3)Vector2.FromDegrees( Game.Random.Float( 360 ) ) * drift + Vector3.Up * rise;
			bubble.Size = Game.Random.Float( LEAST_SIZE, MOST_SIZE );
			ends[bubble] = life;
		}

		// the engine only knows one length of life for all
		effect.OnStep = ( bubble, _ ) =>
		{
			if ( bubble.Age > ends.GetValueOrDefault( bubble ) )
				bubble.Kill();
		};

		holder.AddComponent<Fading>().Seconds = ends.Values.DefaultIfEmpty().Max();
		return holder;
	}
}
