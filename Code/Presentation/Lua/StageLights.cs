using System;

// the lights that are thrown into a scene anew every frame
public sealed class StageLights
{
	private const string PLAIN_IMAGE = "textures/lightcookies/lightcookies_01.vtex";
	private const float INNER_SHARE = 0.5f;

	// gmod's lamps lose less of their light on the way than the game's
	private const float SPOT_FADING = 0.05f;

	private readonly GameObject root;
	private readonly LuaImages images;
	private readonly List<PointLight> lamps = new();
	private readonly List<SpotLight> spots = new();
	private int used_lamps;
	private int used_spots;

	public StageLights( GameObject root, LuaImages images )
	{
		this.root = root;
		this.images = images;
	}

	// forgets the last frame
	public void Reset()
	{
		(used_lamps, used_spots) = (0, 0);
	}

	// turns off what was not used since the last reset
	public void Finish()
	{
		for ( var i = used_lamps; i < lamps.Count; i++ )
		{
			lamps[i].Enabled = false;
		}

		for ( var i = used_spots; i < spots.Count; i++ )
		{
			spots[i].Enabled = false;
		}
	}

	public void Add( in StageLight light )
	{
		if ( light.Cone <= 0 )
		{
			var lamp = Take( lamps, ref used_lamps );
			lamp.Radius = light.Reach;
			Set( lamp, light );
			return;
		}

		var spot = Take( spots, ref used_spots );
		spot.Radius = light.Reach;
		spot.Attenuation = SPOT_FADING;
		spot.ConeOuter = light.Cone / 2;
		spot.ConeInner = light.Cone / 2 * INNER_SHARE;
		spot.Cookie = light.Texture is { IsMissing: false } texture ? images.Find( texture ) : Texture.Load( PLAIN_IMAGE );
		Set( spot, light );
	}

	private static void Set( Light shown, in StageLight light )
	{
		shown.WorldPosition = light.Position;
		shown.WorldRotation = Rotation.From( light.Angles.X, light.Angles.Y, light.Angles.Z );
		shown.LightColor = new Color( light.Colour.X, light.Colour.Y, light.Colour.Z );
		shown.Shadows = light.HasShadows;
	}

	private T Take<T>( List<T> all, ref int used ) where T : Light, new()
	{
		if ( used == all.Count )
			all.Add( new GameObject( root, true, "light" ).AddComponent<T>() );

		var light = all[used++];
		light.Enabled = true;
		return light;
	}
}
