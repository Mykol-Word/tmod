using System;
using Vector = System.Numerics.Vector3;

// gmod's functions that change the whole picture of the world
public sealed class ScreenPassApi
{
	// how large gmod's small copies of the screen are compared to it
	private const float SMALL_COPY = 4;
	private const int MAX_PASSES = 8;
	private const float PATTERN_SIZE = 64;
	private const int PATTERN_ROWS = 8;

	// how long the last frames are remembered without being asked for
	private const double MEMORY_TIME = 0.5;

	private readonly ClientLua lua;
	private double last_memory = double.NegativeInfinity;
	private double next_memory;

	public ScreenPassApi( ClientLua lua )
	{
		this.lua = lua;

		void Replace( string name, Func<Func<int, float>, LuaCall, ScreenPass> read )
		{
			lua.Replace( $"Global.{name}", call => Draw( read( index => (float)call.Number( index ), call ) ) );
		}

		Replace( "DrawSharpen", ( get, _ ) => new ScreenPass( ScreenPassKind.Sharpen ) { Strength = get( 1 ), Size = (get( 2 ) / Width, get( 2 ) / Height) } );
		Replace( "DrawSobel", ( get, _ ) => new ScreenPass( ScreenPassKind.Outline ) { Threshold = get( 1 ), Size = (1 / Width, 1 / Height) } );
		Replace( "DrawSunbeams", ( get, _ ) => new ScreenPass( ScreenPassKind.Sunbeams ) { Threshold = get( 1 ), Strength = get( 2 ), Size = (get( 3 ), get( 3 ) * Width / Height), Place = (get( 4 ), get( 5 )) } );
		Replace( "DrawBokehDOF", ( get, _ ) => new ScreenPass( ScreenPassKind.Focus ) { Strength = get( 1 ), Threshold = get( 2 ), Saturation = get( 3 ) } );
		Replace( "DrawTexturize", ( get, call ) => new ScreenPass( ScreenPassKind.Pattern ) { Size = (Width / PATTERN_SIZE * get( 1 ), Height / PATTERN_SIZE / PATTERN_ROWS * get( 1 )), Image = call.Object<LuaMaterial>( 2, "IMaterial" ).Texture } );
		Replace( "DrawBloom", ( get, _ ) => new ScreenPass( ScreenPassKind.Bloom )
		{
			Threshold = get( 1 ),
			Strength = get( 2 ),
			Size = (get( 3 ) * MathF.Sqrt( Math.Clamp( get( 5 ), 1, MAX_PASSES ) ) * SMALL_COPY / Width, get( 4 ) * MathF.Sqrt( Math.Clamp( get( 5 ), 1, MAX_PASSES ) ) * SMALL_COPY / Height),
			Saturation = get( 6 ),
			Colour = new Vector( get( 7 ), get( 8 ), get( 9 ) )
		} );
		lua.Replace( "Global.DrawToyTown", call =>
		{
			for ( var i = 0; i < Math.Clamp( call.Integer( 1 ), 0, MAX_PASSES ); i++ )
			{
				Draw( new ScreenPass( ScreenPassKind.Toytown ) { Size = (1 / Width, 1 / Height), Threshold = (float)call.Number( 2 ) / Height } );
			}
		} );
		lua.Replace( "Global.DrawMotionBlur", call => DrawMemory( (float)call.Number( 1 ), (float)call.Number( 2 ), call.Number( 3 ) ) );
	}

	private float Width => lua.Screen.Width;
	private float Height => lua.Screen.Height;

	// mixes the last frames into this one, and remembers it once enough time went by
	private void DrawMemory( float remembered, float strength, double delay )
	{
		if ( strength == 0 )
			return;

		var now = lua.RealTime;
		var is_new = now - last_memory > MEMORY_TIME;
		var is_due = is_new || now >= next_memory && remembered > 0;

		if ( is_due )
			next_memory = now + delay;

		last_memory = now;
		Draw( new ScreenPass( ScreenPassKind.Memory ) { Strength = Math.Clamp( strength, 0, 1 ), Remembered = is_new ? 1 : is_due ? Math.Clamp( remembered, 0, 1 ) : 0 } );
	}

	private void Draw( ScreenPass pass )
	{
		lua.Surface.Canvas?.DrawPass( pass );
	}
}
