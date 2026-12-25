using System;
using System.Numerics;

// gmod's surface library and the parts of render and cam that change how it draws
public sealed class SurfaceApi
{
	private const int FULL = 255;
	private const int CIRCLE_CORNERS = 48;
	private const int MAX_CORNERS = 4096;
	private const float DESIGN_HEIGHT = 480;
	private const int LOWEST_FONT = 4;
	private const int DEFAULT_FONT_SIZE = 13;
	private const int DEFAULT_WEIGHT = 500;
	private const string DEFAULT_FONT = "Default";

	private readonly ClientLua lua;
	private readonly Dictionary<string, LuaFont> fonts = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<(string Text, LuaFont Font), (float Width, float Height)> sizes = new();
	private readonly List<string> texture_names = [""];
	private readonly Stack<Frame> outer = new();
	private Stack<Matrix4x4> transforms = new();
	private readonly Stack<LuaTexture> targets = new();

	private Paint colour = new( FULL, FULL, FULL );
	private Paint text_colour = new( FULL, FULL, FULL );
	private LuaMaterial material;
	private string font = DEFAULT_FONT;
	private float text_x;
	private float text_y;
	private float alpha = 1;
	private bool is_unclipped;
	private ScreenRect? scissor;
	private Stencil? stencil;
	private CanvasBlend? blend;
	private ScreenRect? view;

	// what to go back to after drawing somewhere else for a while
	private readonly record struct Frame( ICanvas Canvas, (float X, float Y) Origin, ScreenRect Area, float Alpha, bool IsUnclipped, ScreenRect? Scissor, Stack<Matrix4x4> Transforms );

	// where drawing goes, or null while nothing may be drawn
	public ICanvas Canvas { get; private set; }

	// the screen position of what is being drawn, and the part of the screen it may cover
	public (float X, float Y) Origin { get; private set; }
	public ScreenRect Area { get; private set; }

	// the size of the texture being drawn on, or else of the screen
	public ScreenRect Whole => View is { } view ? view with { X = 0, Y = 0 } : targets.TryPeek( out var target ) ? new ScreenRect( 0, 0, target.Width, target.Height ) : new ScreenRect( 0, 0, lua.Screen.Width, lua.Screen.Height );
	public bool HasTarget => targets.Count > 0;
	public LuaTexture Target => targets.TryPeek( out var target ) ? target : null;

	// which pixels everything drawn reaches, or null for all
	public Stencil? Stencil
	{
		get => stencil;
		set
		{
			if ( stencil == value )
				return;

			stencil = value;
			Canvas?.SetStencil( value );
		}
	}

	// how everything drawn mixes with what is behind it, or null for each material's own way
	public CanvasBlend? Blend
	{
		get => blend;
		set
		{
			blend = value;
			Canvas?.SetBlend( value );
		}
	}

	// the part of the screen or texture that counts as all of it, or null for everything
	public ScreenRect? View
	{
		get => view;
		set
		{
			view = value;
			Move( value is { } area ? (area.X, area.Y) : (0, 0), value ?? Whole, alpha );
		}
	}

	// true while drawing only leaves numbers for stencils
	public bool HidesColour { get; set; }

	// what everything drawn is moved by
	public Matrix4x4 Transform => transforms.TryPeek( out var transform ) ? transform : Matrix4x4.Identity;

	public SurfaceApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;

		void AddState( string address, Action<LuaCall> change )
		{
			api.Add( address, call =>
			{
				change( call );
				return call.Return();
			} );
		}

		// adds a function that draws, which gmod ignores outside its drawing hooks
		void AddDraw( string address, Action<LuaCall> draw )
		{
			AddState( address, call =>
			{
				if ( Canvas is not null )
					draw( call );
			} );
		}

		AddState( "surface.SetDrawColor", call => colour = ReadColour( call, 1 ) );
		AddState( "surface.SetTextColor", call => text_colour = ReadColour( call, 1 ) );
		api.Add( "surface.GetDrawColor", call => call.Return( MakeColour( colour ) ) );
		api.Add( "surface.GetTextColor", call => call.Return( MakeColour( text_colour ) ) );
		AddState( "surface.SetAlphaMultiplier", call => alpha = Math.Clamp( (float)call.Number( 1 ), 0, 1 ) );
		api.Add( "surface.GetAlphaMultiplier", call => call.Return( alpha ) );
		AddState( "surface.SetMaterial", call => material = call.Object<LuaMaterial>( 1, "IMaterial" ) );
		AddState( "surface.SetTexture", call => material = call.Integer( 1 ) is > 0 and var id && id < texture_names.Count ? lua.Materials.Find( texture_names[id] ) : null );
		AddState( "surface.SetFont", call => SetFont( call.String( 1 ) ) );
		AddState( "surface.SetTextPos", call => (text_x, text_y) = (call.Integer( 1 ), call.Integer( 2 )) );
		api.Add( "surface.GetTextPos", call => call.Return( text_x, text_y ) );
		AddState( "surface.CreateFont", CreateFont );
		api.Add( "surface.GetTextureID", call => call.Return( GetTextureId( call.String( 1 ) ) ) );
		api.Add( "surface.GetTextureNameByID", call => call.Return( texture_names.ElementAtOrDefault( call.Integer( 1 ) ) ?? "" ) );
		api.Add( "surface.GetTextureSize", call =>
		{
			var texture = lua.Materials.Find( texture_names.ElementAtOrDefault( call.Integer( 1 ) ) ?? "" ).Texture;
			return call.Return( texture.Width, texture.Height );
		} );
		api.Add( "surface.GetTextSize", call =>
		{
			var (width, height) = Measure( call.Runtime.ToText( call.Any( 1 ) ), font );
			return call.Return( width, height );
		} );
		api.Add( "surface.ScreenWidth", call => call.Return( lua.Screen.Width ) );
		api.Add( "surface.ScreenHeight", call => call.Return( lua.Screen.Height ) );
		api.Add( "Global.ScrW", call => call.Return( Whole.Width ) );
		api.Add( "Global.ScrH", call => call.Return( Whole.Height ) );

		foreach ( var name in new[] { "Global.DisableClipping", "surface.DisableClipping" } )
		{
			api.Add( name, call =>
			{
				var was = is_unclipped;
				is_unclipped = call[1].IsTrue;
				Clip();
				return call.Return( was );
			} );
		}

		AddState( "render.SetScissorRect", call =>
		{
			var (x, y) = ((float)call.Number( 1 ), (float)call.Number( 2 ));
			scissor = call[5].IsTrue ? new ScreenRect( x, y, Math.Max( (float)call.Number( 3 ) - x, 0 ), Math.Max( (float)call.Number( 4 ) - y, 0 ) ) : null;
			Clip();
		} );
		api.Add( "surface.GetScissorRect", call => call.Return( [!is_unclipped, Area.X, Area.Y, Area.Right, Area.Bottom] ) );
		api.Add( "surface.GetPanelPaintState", call => call.Return( new LuaTable
		{
			["translate_x"] = Origin.X,
			["translate_y"] = Origin.Y,
			["scissor_enabled"] = !is_unclipped,
			["scissor_left"] = Area.X,
			["scissor_top"] = Area.Y,
			["scissor_right"] = Area.Right,
			["scissor_bottom"] = Area.Bottom
		} ) );

		AddDraw( "surface.DrawRect", call => Canvas.DrawRect( ReadArea( call ), Fade( colour ) ) );
		AddDraw( "surface.DrawTexturedRect", call => DrawTexture( ReadArea( call ), 0, 0, 1, 1, 0 ) );
		AddDraw( "surface.DrawTexturedRectRotated", call =>
		{
			var area = ReadArea( call );
			DrawTexture( area with { X = area.X - area.Width / 2, Y = area.Y - area.Height / 2 }, 0, 0, 1, 1, (float)call.Number( 5 ) );
		} );

		foreach ( var name in new[] { "surface.DrawTexturedRectUV", "surface.DrawTexturedRectRawUV" } )
		{
			AddDraw( name, call => DrawTexture( ReadArea( call ), (float)call.Number( 5 ), (float)call.Number( 6 ), (float)call.Number( 7 ), (float)call.Number( 8 ), 0 ) );
		}

		AddDraw( "surface.DrawOutlinedRect", call => DrawOutline( ReadArea( call ), Math.Max( call.Integer( 5, 1 ), 0 ), Fade( colour ) ) );
		AddDraw( "surface.DrawLine", call => Canvas.DrawLine( Origin.X + (float)call.Number( 1 ), Origin.Y + (float)call.Number( 2 ), Origin.X + (float)call.Number( 3 ), Origin.Y + (float)call.Number( 4 ), Fade( colour ) ) );
		AddDraw( "surface.DrawPoly", call => DrawPolygon( call.Table( 1 ) ) );
		AddDraw( "surface.DrawCircle", call =>
		{
			var (x, y, radius) = (Origin.X + (float)call.Number( 1 ), Origin.Y + (float)call.Number( 2 ), (float)call.Number( 3 ));
			var line = Fade( ReadColour( call, 4 ) );

			for ( var i = 0; i < CIRCLE_CORNERS; i++ )
			{
				var from = MathF.SinCos( MathF.Tau * i / CIRCLE_CORNERS );
				var to = MathF.SinCos( MathF.Tau * (i + 1) / CIRCLE_CORNERS );
				Canvas.DrawLine( x + from.Cos * radius, y + from.Sin * radius, x + to.Cos * radius, y + to.Sin * radius, line );
			}
		} );
		AddState( "surface.DrawText", call =>
		{
			var text = call.Runtime.ToText( call.Any( 1 ) );
			DrawText( text, font, text_x, text_y, text_colour );
			text_x += Measure( text, font ).Width;
		} );

		AddCamera( api, AddState );
	}

	// adds what moves drawing around and into textures
	private void AddCamera( LuaApi api, Action<string, Action<LuaCall>> add )
	{
		add( "cam.PushModelMatrix", call =>
		{
			var matrix = ToMatrix( call.Matrix( 1 ) );
			transforms.Push( call[2].IsTrue ? matrix * Transform : matrix );
			Canvas?.SetTransform( Transform );
		} );
		add( "cam.PopModelMatrix", _ =>
		{
			transforms.TryPop( out var _ );
			Canvas?.SetTransform( Transform );
		} );
		api.Add( "cam.GetModelMatrix", call => call.Return( ToMatrix( api, Transform ) ) );

		add( "render.PushRenderTarget", call =>
		{
			BeginTarget( call.Object<LuaTexture>( 1, "ITexture" ) );
		} );
		add( "render.PopRenderTarget", _ => EndTarget() );
		add( "render.SetRenderTarget", call =>
		{
			EndTarget();

			if ( call[1].Reference is LuaTexture target )
				BeginTarget( target );
		} );
		api.Add( "render.GetRenderTarget", call => call.Return( targets.TryPeek( out var target ) ? target : LuaValue.Nil ) );
		add( "render.Clear", call =>
		{
			// the screen itself belongs to the game
			if ( targets.Count > 0 )
				Canvas?.Clear( ReadColour( call, 1 ) );
		} );
	}

	// draws something with lua, whose positions start from the top left of the screen
	public void Draw( ICanvas canvas, Action draw )
	{
		var depth = outer.Count;
		Begin( canvas, Whole );
		draw();
		lua.Render.Reset();
		view = null;

		// scripts that fail leave things on
		while ( targets.TryPop( out var _ ) )
		{
			canvas.EndTarget();
		}

		while ( outer.Count > depth )
		{
			End();
		}
	}

	// starts drawing somewhere else until the matching end, limited to an area if there is one
	public void Begin( ICanvas canvas, ScreenRect? area )
	{
		var is_other = Canvas != canvas;
		outer.Push( new Frame( Canvas, Origin, Area, alpha, is_unclipped, scissor, transforms ) );
		Canvas = canvas;
		transforms = new Stack<Matrix4x4>();
		is_unclipped = area is null;
		scissor = null;
		Move( (0, 0), area ?? default );
		Canvas?.SetTransform( Transform );

		if ( is_other )
			TellState();
	}

	// goes back to where drawing went before
	public void End()
	{
		var before = Canvas;
		(Canvas, var origin, var area, var alpha, is_unclipped, scissor, transforms) = outer.Pop();
		Move( origin, area, alpha );
		Canvas?.SetTransform( Transform );

		if ( Canvas != before )
			TellState();
	}

	// tells what is drawn on now how everything on it is drawn
	private void TellState()
	{
		Canvas?.SetStencil( stencil );
		Canvas?.SetBlend( blend );
	}

	// draws on a texture until the matching end
	public void BeginTarget( LuaTexture target )
	{
		view = null;
		targets.Push( target );
		Canvas?.BeginTarget( target );
	}

	public void EndTarget()
	{
		view = null;

		if ( targets.TryPop( out var _ ) )
			Canvas?.EndTarget();
	}

	// moves where positions start from and what may be covered
	public void Move( (float X, float Y) origin, ScreenRect area, float alpha = 1 )
	{
		Origin = origin;
		Area = area;
		this.alpha = alpha;
		Clip();
	}

	// draws text at a position without lua having set anything
	public void DrawText( string text, string font, float x, float y, Paint colour )
	{
		if ( Canvas is not null && text.Length > 0 && Find( font ) is { } found )
			Canvas.DrawText( Decode( Translate( text ) ), found, Origin.X + x, Origin.Y + y, Fade( colour ) );
	}

	public void DrawImage( LuaMaterial image, float width, float height )
	{
		Canvas?.DrawTexture( image, new ScreenRect( Origin.X, Origin.Y, width, height ), 0, 0, 1, 1, 0, Fade( new Paint( FULL, FULL, FULL ) ) );
	}

	public void DrawRect( float x, float y, float width, float height, Paint colour )
	{
		Canvas?.DrawRect( new ScreenRect( Origin.X + x, Origin.Y + y, width, height ), Fade( colour ) );
	}

	// returns the size of text, which may have several lines
	public (float Width, float Height) Measure( string text, string font )
	{
		if ( Find( font ) is not { } found )
			return (0, 0);

		if ( sizes.TryGetValue( (text, found), out var known ) )
			return known;

		if ( sizes.Count > MAX_CORNERS )
			sizes.Clear();

		var width = 0f;
		var height = 0f;

		foreach ( var line in Decode( Translate( text ) ).Split( '\n' ) )
		{
			var size = lua.Screen.Measure( line.Length > 0 ? line : " ", found );
			width = Math.Max( width, line.Length > 0 ? size.Width : 0 );
			height += size.Height;
		}

		return sizes[(text, found)] = (MathF.Ceiling( width ), MathF.Ceiling( height ));
	}

	public bool HasFont( string name )
	{
		return fonts.ContainsKey( name );
	}

	// returns a font by its name, or the default if there is none
	public LuaFont Find( string name )
	{
		return fonts.GetValueOrDefault( name ) ?? fonts.GetValueOrDefault( DEFAULT_FONT );
	}

	// adds gmod's own fonts, from lines of a name, face, size, weight and style
	public void AddFonts( string text )
	{
		foreach ( var line in text.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.TrimEnd().Split( '|' );
			var style = parts.Length > 4 ? parts[4] : "";
			var scale = style.Contains( "scaled" ) ? lua.Screen.Height / DESIGN_HEIGHT : 1;
			fonts[parts[0]] = new LuaFont( parts[1], MathF.Round( int.Parse( parts[2] ) * scale ), int.Parse( parts[3] ) )
			{
				IsItalic = style.Contains( "italic" ),
				IsUnderlined = style.Contains( "underline" ),
				HasShadow = style.Contains( "shadow" ),
				HasOutline = style.Contains( "outline" )
			};
		}
	}

	// returns the text a phrase like #close stands for, or the text itself
	public string Translate( string text )
	{
		return text.Length > 1 && text[0] == '#' && lua.Phrases.TryGetValue( text[1..], out var phrase ) ? phrase : text;
	}

	private static string Decode( string text )
	{
		return System.Text.Encoding.UTF8.GetString( System.Text.Encoding.Latin1.GetBytes( text ) );
	}

	private void SetFont( string name )
	{
		if ( !HasFont( name ) )
			lua.Api.ReportMissing( $"font {name}" );

		font = name;
	}

	private void CreateFont( LuaCall call )
	{
		var data = call.Table( 2 );
		var size = data["size"].TryNumber( out var number ) ? (float)number : DEFAULT_FONT_SIZE;
		fonts[call.String( 1 )] = new LuaFont( data["font"].String?.Text ?? "Arial", Math.Clamp( size, LOWEST_FONT, FULL ), data["weight"].TryNumber( out var weight ) ? (int)weight : DEFAULT_WEIGHT )
		{
			IsItalic = data["italic"].IsTrue,
			IsUnderlined = data["underline"].IsTrue,
			IsStruck = data["strikeout"].IsTrue,
			HasShadow = data["shadow"].IsTrue,
			HasOutline = data["outline"].IsTrue,
			Blur = data["blursize"].TryNumber( out var blur ) ? (float)blur : 0,
			IsAdditive = data["additive"].IsTrue
		};
	}

	// returns true if there is a picture for the number a script got for a texture
	public bool HasTexture( int id )
	{
		return texture_names.ElementAtOrDefault( id ) is { } name && !lua.Materials.Find( name ).IsMissing;
	}

	private int GetTextureId( string name )
	{
		var id = texture_names.IndexOf( name );

		if ( id >= 0 )
			return id;

		texture_names.Add( name );
		return texture_names.Count - 1;
	}

	// returns a rectangle from the first four arguments, where gmod drops fractions
	private ScreenRect ReadArea( LuaCall call )
	{
		return new ScreenRect( Origin.X + call.Integer( 1 ), Origin.Y + call.Integer( 2 ), call.Integer( 3 ), call.Integer( 4 ) );
	}

	private void DrawTexture( ScreenRect area, float u0, float v0, float u1, float v1, float degrees )
	{
		if ( material is null )
			DrawTurned( area, degrees );
		else if ( ScreenFilterApi.Read( lua, material ) is { } filter )
			Canvas.DrawFilter( area, filter );
		else
			Canvas.DrawTexture( material, area, u0, v0, u1, v1, degrees, Fade( colour ) );
	}

	// draws a plain rectangle turned around its middle
	private void DrawTurned( ScreenRect area, float degrees )
	{
		if ( degrees == 0 )
		{
			Canvas.DrawRect( area, Fade( colour ) );
			return;
		}

		var (sin, cos) = MathF.SinCos( -degrees * MathF.PI / 180 );
		var (x, y) = (area.X + area.Width / 2, area.Y + area.Height / 2);
		var corners = new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select( side =>
		{
			var (across, down) = (side.Item1 * area.Width / 2, side.Item2 * area.Height / 2);
			return new PolygonCorner( x + across * cos - down * sin, y + across * sin + down * cos, 0, 0 );
		} );
		Canvas.DrawPolygon( null, corners.ToArray(), Fade( colour ) );
	}

	public void DrawOutline( ScreenRect area, float line, Paint colour )
	{
		Canvas.DrawRect( area with { Height = line }, colour );
		Canvas.DrawRect( area with { Y = area.Bottom - line, Height = line }, colour );
		Canvas.DrawRect( new ScreenRect( area.X, area.Y + line, line, area.Height - line * 2 ), colour );
		Canvas.DrawRect( new ScreenRect( area.Right - line, area.Y + line, line, area.Height - line * 2 ), colour );
	}

	private void DrawPolygon( LuaTable list )
	{
		if ( list.Length is < 3 or > MAX_CORNERS )
			return;

		var corners = new PolygonCorner[list.Length];

		for ( var i = 0; i < corners.Length; i++ )
		{
			if ( list[i + 1].Table is not { } corner )
				return;

			float Read( string key )
			{
				return corner[key].TryNumber( out var number ) ? (float)number : 0;
			}

			corners[i] = new PolygonCorner( Origin.X + Read( "x" ), Origin.Y + Read( "y" ), Read( "u" ), Read( "v" ) );
		}

		Canvas.DrawPolygon( material, corners, Fade( colour ) );
	}

	// limits the canvas to the area of the panel and what lua limits itself to
	private void Clip()
	{
		if ( is_unclipped )
			Canvas?.SetClip( scissor );
		else
			Canvas?.SetClip( scissor is { } limit ? limit.Overlap( Area ) : Area );
	}

	private Paint Fade( Paint colour )
	{
		return HidesColour ? default : alpha == 1 ? colour : colour with { Alpha = (byte)(colour.Alpha * alpha) };
	}

	// returns gmod's matrix, whose rows are columns here
	private static Matrix4x4 ToMatrix( LuaMatrix matrix )
	{
		var cells = matrix.Cells;
		return Matrix4x4.Transpose( new Matrix4x4( cells[0], cells[1], cells[2], cells[3], cells[4], cells[5], cells[6], cells[7], cells[8], cells[9], cells[10], cells[11], cells[12], cells[13], cells[14], cells[15] ) );
	}

	public static LuaMatrix ToMatrix( LuaApi api, Matrix4x4 transform )
	{
		var cells = Matrix4x4.Transpose( transform );
		return new LuaMatrix { Meta = api.GetClass( "VMatrix" ), Cells = [cells.M11, cells.M12, cells.M13, cells.M14, cells.M21, cells.M22, cells.M23, cells.M24, cells.M31, cells.M32, cells.M33, cells.M34, cells.M41, cells.M42, cells.M43, cells.M44] };
	}

	private LuaValue MakeColour( Paint colour )
	{
		return GlobalApi.MakeColour( lua, (colour.Red, colour.Green, colour.Blue, colour.Alpha) );
	}

	// returns the colour given as a table or as numbers from an argument on
	public static Paint ReadColour( LuaCall call, int index )
	{
		if ( call[index].Table is { } table )
			return ReadColour( table );

		return new Paint( Limit( call.Number( index ) ), Limit( call.Number( index + 1 ) ), Limit( call.Number( index + 2 ) ), Limit( call.Number( index + 3, FULL ) ) );
	}

	// returns the colour in one of gmod's colour tables
	public static Paint ReadColour( LuaTable table )
	{
		byte Read( string key, int standard )
		{
			return Limit( table[key].TryNumber( out var number ) ? number : standard );
		}

		return new Paint( Read( "r", 0 ), Read( "g", 0 ), Read( "b", 0 ), Read( "a", FULL ) );
	}

	private static byte Limit( double number )
	{
		return double.IsNaN( number ) ? (byte)0 : (byte)Math.Clamp( number, 0, FULL );
	}
}
