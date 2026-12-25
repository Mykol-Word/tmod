using System;
using Vector = System.Numerics.Vector3;

// draws the particles of a system as flat pictures, streaks or one long band
public sealed class ParticleRenderer
{
	private const string SPRITES = "render_animated_sprites";
	private const string TRAILS = "render_sprite_trail";
	private const string ROPE = "render_rope";
	private const int UPRIGHT = 1;
	private const int LEVEL = 2;
	private const int MAX_SUBDIVISIONS = 16;
	private const float LONGEST_CYCLE = 1e6f;

	private readonly ParticleSimulation system;
	private readonly LuaMaterial material;
	private readonly SpriteSheet sheet;
	private readonly List<StageCorner> corners = new();
	private readonly List<FileParticle> order = new();
	private readonly string kind;
	private readonly int orientation;
	private readonly int orientation_point;
	private readonly float rate;
	private readonly float second_rate;
	private readonly bool fits_life;
	private readonly bool counts_frames;
	private readonly bool is_sorted;
	private readonly bool is_double;
	private readonly float longest_distance;
	private readonly float fade_seconds;
	private readonly float shortest;
	private readonly float longest;
	private readonly int subdivisions;
	private readonly float texel_size;
	private readonly float scroll;

	// sizes as shares of the distance they are seen from
	private readonly float smallest;
	private readonly float largest;
	private readonly float fade_start;
	private readonly float fade_end;
	private readonly float farthest;
	private readonly float far_fade;

	public ParticleRenderer( ParticleSimulation system, DmxElement values, LuaMaterial material, SpriteSheet sheet )
	{
		this.system = system;
		this.material = material;
		this.sheet = sheet;
		kind = values.GetText( "functionName" ).ToLowerInvariant();
		orientation = values.GetInt( "orientation_type" );
		orientation_point = values.GetInt( "orientation control point", -1 );
		rate = values.GetFloat( "animation rate", 0.1f );
		second_rate = values.GetFloat( "second sequence animation rate" );
		fits_life = values.GetBool( "animation_fit_lifetime" );
		counts_frames = values.GetBool( "use animation rate as FPS" );
		is_double = material.Is( "$dualsequence" );
		is_sorted = system.Definition.Values.GetBool( "Sort particles", true ) && !material.IsAdditive;
		longest_distance = system.Definition.Values.GetFloat( "maximum draw distance", 100000 );
		fade_seconds = values.GetFloat( "length fade in time" );
		(shortest, longest) = (values.GetFloat( "min length" ), values.GetFloat( "max length", 2000 ));
		subdivisions = Math.Clamp( values.GetInt( "subdivision_count", 3 ), 1, MAX_SUBDIVISIONS );
		texel_size = Math.Max( 0.001f, values.GetFloat( "texel_size", 4 ) );
		scroll = values.GetFloat( "texture_scroll_rate" );
		(smallest, largest) = (material.GetNumber( "$minsize", 0 ), material.GetNumber( "$maxsize", 20 ));
		(fade_start, fade_end) = (material.GetNumber( "$startfadesize", 10 ), material.GetNumber( "$endfadesize", 20 ));
		(farthest, far_fade) = (material.GetNumber( "$maxdistance", 100000 ), Math.Max( 1, material.GetNumber( "$farfadeinterval", 400 ) ));
	}

	// returns true if this way of drawing is there
	public static bool IsKnown( DmxElement values )
	{
		return values.GetText( "functionName" ).ToLowerInvariant() is SPRITES or TRAILS or ROPE;
	}

	public void Draw( StageApi stage, Paint colour )
	{
		var eyes = stage.Camera.Position;

		if ( system.Particles.Count == 0 || Vector.Distance( eyes, system.GetPoint( 0 ).Position ) > longest_distance )
			return;

		corners.Clear();

		if ( kind == ROPE )
		{
			AddRope( eyes, colour );
			stage.DrawTriangles( material, corners );
			return;
		}

		order.Clear();
		order.AddRange( system.Particles );

		if ( is_sorted )
			order.Sort( ( a, b ) => Vector.DistanceSquared( b.Position, eyes ).CompareTo( Vector.DistanceSquared( a.Position, eyes ) ) );

		foreach ( var particle in order )
		{
			var (radius, share) = GetSize( particle, Vector.Distance( particle.Position, eyes ) );
			var paint = Mix( particle, colour with { Alpha = (byte)(colour.Alpha * share) } );

			if ( paint.Alpha == 0 || radius <= 0 )
				continue;

			if ( kind == TRAILS )
				AddTrail( particle, paint, radius, eyes );
			else
				AddSprite( particle, paint, radius, stage.Camera );
		}

		stage.DrawTriangles( material, corners );
	}

	// returns how large a particle is seen from a distance, and how much is left of it, as what fills the screen fades out
	private (float Radius, float Share) GetSize( FileParticle particle, float distance )
	{
		var radius = Math.Max( particle.Radius, smallest * distance );
		var share = 1 - ParticleMath.Remap( radius, fade_start * distance, fade_end * distance, 0, 1 );
		share *= 1 - Math.Clamp( (distance - (farthest - far_fade)) / far_fade, 0, 1 );
		return (Math.Min( radius, largest * distance ), share);
	}

	private static Paint Mix( FileParticle particle, Paint colour )
	{
		var mixed = particle.Colour * new Vector( colour.Red, colour.Green, colour.Blue );
		return new Paint( (byte)Math.Clamp( mixed.X, 0, 255 ), (byte)Math.Clamp( mixed.Y, 0, 255 ), (byte)Math.Clamp( mixed.Z, 0, 255 ), (byte)Math.Clamp( particle.Alpha * colour.Alpha, 0, 255 ) );
	}

	private void AddSprite( FileParticle particle, Paint paint, float radius, in StageCamera camera )
	{
		var (right, up) = GetPlane( particle, camera );
		var (sin, cos) = MathF.SinCos( particle.Rotation );
		var across = (right * cos + up * sin) * radius;
		var down = (right * sin - up * cos) * radius;
		AddQuad( particle, paint, particle.Position - across - down, particle.Position + across - down, particle.Position + across + down, particle.Position - across + down );
	}

	// returns the directions a particle's picture goes to the right and up in
	private (Vector Right, Vector Up) GetPlane( FileParticle particle, in StageCamera camera )
	{
		var (turned, straight) = MathF.SinCos( particle.Yaw );

		if ( orientation == LEVEL )
		{
			var (forward, left, _) = SourceMath.GetAxes( orientation_point >= 0 ? system.GetPoint( orientation_point ).Angles : Vector.Zero );
			return (-left, forward);
		}

		if ( orientation == UPRIGHT )
		{
			var across = SourceMath.Normalize( Vector.Cross( particle.Position - camera.Position, Vector.UnitZ ) );
			return (across * straight + Vector.Cross( Vector.UnitZ, across ) * turned, Vector.UnitZ);
		}

		var (ahead, side, top) = SourceMath.GetAxes( camera.Angles );
		return (ahead * turned - side * straight, top);
	}

	private void AddTrail( FileParticle particle, Paint paint, float radius, Vector eyes )
	{
		var step = particle.Position - particle.Previous;
		var length = step.Length() / system.LastStep * particle.TrailLength;
		var age = system.GetAge( particle );

		if ( fade_seconds > 0 && age < fade_seconds )
			length *= age / fade_seconds;

		length = Math.Clamp( length, Math.Min( shortest, longest ), longest );

		if ( length <= 0 || step == Vector.Zero )
			return;

		var tail = particle.Position - SourceMath.Normalize( step ) * length;
		var across = SourceMath.Normalize( Vector.Cross( step, eyes - particle.Position ) ) * Math.Min( radius, length );
		AddQuad( particle, paint, particle.Position - across, particle.Position + across, tail + across, tail - across );
	}

	private void AddQuad( FileParticle particle, Paint paint, Vector a, Vector b, Vector c, Vector d )
	{
		var (now, next, blend) = GetFrame( particle, particle.Sequence, rate );
		var second = is_double ? GetFrame( particle, particle.SecondSequence, second_rate ).Now : default;

		StageCorner Make( Vector place, float across, float down )
		{
			return new StageCorner( place, Pick( now.Left, now.Right, across ), Pick( now.Top, now.Bottom, down ), paint )
			{
				Next = (Pick( next.Left, next.Right, across ), Pick( next.Top, next.Bottom, down )),
				Second = (Pick( second.Left, second.Right, across ), Pick( second.Top, second.Bottom, down )),
				Blend = blend
			};
		}

		var (first, third) = (Make( a, 0, 0 ), Make( c, 1, 1 ));
		corners.AddRange( [first, Make( b, 1, 0 ), third, first, third, Make( d, 0, 1 )] );
	}

	private static float Pick( float from, float to, float share )
	{
		return from + (to - from) * share;
	}

	private (SheetArea Now, SheetArea Next, float Blend) GetFrame( FileParticle particle, int sequence, float rate )
	{
		if ( sheet is null )
			return (SheetArea.ALL, SheetArea.ALL, 0);

		var age = system.GetAge( particle );
		var cycle = fits_life ? age / particle.Life * rate : counts_frames ? age * rate / sheet.GetLength( sequence ) : age * rate;
		return sheet.Get( sequence, cycle % LONGEST_CYCLE );
	}

	// draws one band through all particles in the order they were made
	private void AddRope( Vector eyes, Paint colour )
	{
		var all = system.Particles;
		var height = Math.Max( 1, material.Texture?.Height ?? 1 );
		var along = system.Time * scroll / height;
		(StageCorner Left, StageCorner Right)? last = null;

		for ( var i = 0; i + 1 < all.Count; i++ )
		{
			var (before, from, to, after) = (all[Math.Max( 0, i - 1 )], all[i], all[i + 1], all[Math.Min( all.Count - 1, i + 2 )]);
			var length = Vector.Distance( from.Position, to.Position );

			for ( var j = last is null ? 0 : 1; j <= subdivisions; j++ )
			{
				var share = j / (float)subdivisions;
				var place = Bend( before.Position, from.Position, to.Position, after.Position, share );
				var way = Bend( before.Position, from.Position, to.Position, after.Position, share + 0.01f ) - place;
				var side = SourceMath.Normalize( Vector.Cross( way, eyes - place ) ) * Pick( from.Radius, to.Radius, share );
				var (start, end) = (Mix( from, colour ), Mix( to, colour ));
				var paint = new Paint( (byte)Pick( start.Red, end.Red, share ), (byte)Pick( start.Green, end.Green, share ), (byte)Pick( start.Blue, end.Blue, share ), (byte)Pick( start.Alpha, end.Alpha, share ) );
				var down = along + length * share / (texel_size * height);
				var (left, right) = (new StageCorner( place - side, 0, down, paint ) { Next = (0, down) }, new StageCorner( place + side, 1, down, paint ) { Next = (1, down) });

				if ( last is { } old )
					corners.AddRange( [old.Left, old.Right, right, old.Left, right, left] );

				last = (left, right);
			}

			along += length / (texel_size * height);
		}
	}

	// returns a place on a smooth curve through four points, between the second and the third
	private static Vector Bend( Vector a, Vector b, Vector c, Vector d, float share )
	{
		var square = share * share;
		return 0.5f * (2 * b + (c - a) * share + (2 * a - 5 * b + 4 * c - d) * square + (3 * b - a - 3 * c + d) * square * share);
	}
}
