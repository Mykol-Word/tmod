using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

// the parts of gmod's render library that change which pixels drawing reaches, and that read and copy what is drawn
public sealed class RenderApi
{
	private const int FULL = 255;
	private const int DIRECTX = 95;
	private const int MAX_TEXTURE = 4096;
	private const int MAX_CUTS = 6;
	private const int DEFAULT_QUALITY = 70;
	private const float NEAR = 7;
	private const float FAR = 28377;

	// the ways of mixing that gmod's factors for what is drawn and what is behind it add up to
	private const int ZERO = 0;
	private const int ONE = 1;
	private const int BEHIND = 2;
	private const int INVERSE_ALPHA = 5;
	private const int OWN = 9;

	// how light falls has no use to change, since that is up to the game
	private static readonly string[] LIGHTING =
	[
		"BindLocalCubemap", "PopFlashlightMode", "PushFlashlightMode", "RedownloadAllLightmaps", "RenderFlashlights", "ResetModelLighting", "ResetToneMappingScale",
		"SetAmbientLight", "SetGoalToneMappingScale", "SetLightingMode", "SetLightingOrigin", "SetLightmapTexture", "SetLocalModelLights", "SetModelLighting",
		"SetShadowColor", "SetShadowDirection", "SetShadowDistance", "SetShadowsDisabled", "SetToneMappingScaleLinear", "SuppressEngineLighting", "TurnOnToneMapping"
	];

	// what only matters to a renderer that works in gmod's steps
	private static readonly string[] STEPS =
	[
		"ClearDepth", "CullMode", "DepthRange", "OverrideAlphaWriteEnable", "OverrideDepthEnable", "PopFilterMag", "PopFilterMin", "PushFilterMag", "PushFilterMin",
		"SetWriteDepthToDestAlpha", "Spin", "UpdateFullScreenDepthTexture", "UpdatePowerOfTwoTexture", "UpdateRefractTexture", "UpdateScreenEffectTexture"
	];

	private readonly ClientLua lua;
	private readonly List<StageCut> cuts = new();
	private Stencil stencil = new();
	private bool uses_stencil;
	private bool uses_cuts;

	// what cuts off drawing in the world right now
	public IReadOnlyList<StageCut> Cuts => uses_cuts ? cuts : [];

	public RenderApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;

		void Add( string name, Action<LuaCall> action )
		{
			api.Add( $"render.{name}", call =>
			{
				action( call );
				return call.Return();
			} );
		}

		foreach ( var name in LIGHTING.Concat( STEPS ) )
		{
			Add( name, _ => { } );
		}

		AddStencils( Add );
		AddTargets( api, Add );

		api.Add( "render.EnableClipping", call =>
		{
			var before = uses_cuts;
			uses_cuts = call[1].IsTrue;
			return call.Return( before );
		} );
		Add( "PushCustomClipPlane", call =>
		{
			if ( cuts.Count < MAX_CUTS )
				cuts.Add( new StageCut( call.Vector( 1 ), (float)call.Number( 2 ) ) );
		} );
		Add( "PopCustomClipPlane", _ =>
		{
			if ( cuts.Count > 0 )
				cuts.RemoveAt( cuts.Count - 1 );
		} );
		api.Add( "Entity:SetRenderClipPlaneEnabled", call =>
		{
			call.Entity( 1 ).IsCut = call[2].IsTrue;
			return call.Return();
		} );
		api.Add( "Entity:SetRenderClipPlane", call =>
		{
			call.Entity( 1 ).Cut = new StageCut( call.Vector( 2 ), (float)call.Number( 3 ) );
			return call.Return();
		} );

		foreach ( var name in new[] { "OverrideBlend", "OverrideBlendFunc" } )
		{
			Add( name, call => lua.Surface.Blend = call[1].IsTrue ? FindBlend( call.Integer( 2 ), call.Integer( 3 ) ) : null );
		}

		// what is not written cannot be seen
		Add( "OverrideColorWriteEnable", call => lua.Surface.HidesColour = call[1].IsTrue && !call[2].IsTrue );

		api.Add( "render.GetDXLevel", call => call.Return( DIRECTX ) );
		api.Add( "render.GetHDREnabled", call => call.Return( true ) );
		api.Add( "render.GetToneMappingScaleLinear", call => call.Return( VectorApi.Make( api, Vector.One ) ) );
		api.Add( "render.MaxTextureWidth", call => call.Return( MAX_TEXTURE ) );
		api.Add( "render.MaxTextureHeight", call => call.Return( MAX_TEXTURE ) );
		api.Add( "render.IsTakingScreenshot", call => call.Return( false ) );

		foreach ( var name in new[] { "SupportsPixelShaders_1_4", "SupportsPixelShaders_2_0", "SupportsVertexShaders_2_0" } )
		{
			api.Add( $"render.{name}", call => call.Return( true ) );
		}

		foreach ( var name in new[] { "GetLightColor", "ComputeLighting" } )
		{
			api.Add( $"render.{name}", call => call.Return( VectorApi.Make( api, lua.World.GetLight( call.Vector( 1 ) ) ) ) );
		}

		api.Add( "render.GetAmbientLightColor", call => call.Return( VectorApi.Make( api, lua.World.Shade ) ) );
		api.Add( "render.ComputeDynamicLighting", call => call.Return( VectorApi.Make( api, Vector.Zero ) ) );
		api.Add( "render.ComputePixelDiameterOfSphere", call => call.Return( lua.Stage.GetPixels( call.Vector( 1 ), (float)call.Number( 2 ) ) ) );

		AddCameras( api );
	}

	// puts everything back for the next frame
	public void Reset()
	{
		cuts.Clear();
		(uses_cuts, uses_stencil, stencil) = (false, false, new Stencil());
		lua.Surface.Stencil = null;
		lua.Surface.Blend = null;
		lua.Surface.HidesColour = false;
	}

	private void AddStencils( Action<string, Action<LuaCall>> add )
	{
		void AddSetting( string name, Func<int, Stencil> change )
		{
			add( name, call =>
			{
				stencil = change( call.Integer( 1 ) );
				Tell();
			} );
		}

		AddSetting( "SetStencilCompareFunction", value => stencil with { Test = (StencilTest)value } );
		AddSetting( "SetStencilFailOperation", value => stencil with { Fail = (StencilAction)value } );
		AddSetting( "SetStencilPassOperation", value => stencil with { Pass = (StencilAction)value } );
		AddSetting( "SetStencilReferenceValue", value => stencil with { Value = value & FULL } );
		AddSetting( "SetStencilTestMask", value => stencil with { TestMask = value & FULL } );
		AddSetting( "SetStencilWriteMask", value => stencil with { WriteMask = value & FULL } );

		// nothing is behind anything on the screen, and what is in the world has no stencils here
		add( "SetStencilZFailOperation", _ => { } );
		add( "SetStencilEnable", call =>
		{
			uses_stencil = call[1].IsTrue;
			Tell();
		} );
		add( "ClearStencil", _ => lua.Surface.Canvas?.ClearStencil( 0 ) );
		add( "ClearStencilBufferRectangle", call =>
		{
			var (x, y) = ((float)call.Number( 1 ), (float)call.Number( 2 ));
			Mark( new Stencil { Pass = StencilAction.Replace, Value = call.Integer( 5 ) & FULL }, new ScreenRect( x, y, (float)call.Number( 3 ) - x, (float)call.Number( 4 ) - y ) );
		} );
		add( "PerformFullScreenStencilOperation", _ => Mark( stencil, lua.Surface.Whole ) );
		add( "ClearBuffersObeyStencil", call =>
		{
			if ( call[5].IsTrue || lua.Surface.HasTarget )
				lua.Surface.Canvas?.DrawRect( lua.Surface.Whole, SurfaceApi.ReadColour( call, 1 ) );
		} );
	}

	// changes the numbers of an area's pixels without anything to see
	private void Mark( Stencil change, ScreenRect area )
	{
		if ( lua.Surface.Canvas is not { } canvas )
			return;

		canvas.SetStencil( change );
		canvas.DrawRect( area, default );
		canvas.SetStencil( lua.Surface.Stencil );
	}

	private void Tell()
	{
		lua.Surface.Stencil = uses_stencil ? stencil : null;
	}

	// adds what draws textures over others and reads them
	private void AddTargets( LuaApi api, Action<string, Action<LuaCall>> add )
	{
		add( "DrawScreenQuad", _ => DrawQuad( lua.Surface.Whole ) );
		add( "DrawScreenQuadEx", call => DrawQuad( new ScreenRect( (float)call.Number( 1 ), (float)call.Number( 2 ), (float)call.Number( 3 ), (float)call.Number( 4 ) ) ) );
		add( "CopyRenderTargetToTexture", call => Copy( lua.Surface.Target, call.Object<LuaTexture>( 1, "ITexture" ) ) );
		lua.Replace( "render.BlurRenderTarget", call =>
		{
			var target = call.Object<LuaTexture>( 1, "ITexture" );
			lua.Surface.BeginTarget( target );
			lua.Surface.Canvas?.DrawFilter( lua.Surface.Whole, new CanvasFilter { Blur = (float)Math.Max( call.Number( 2, 1 ), call.Number( 3, 1 ) ) } );
			lua.Surface.EndTarget();
		} );
		add( "SetRenderTargetEx", call =>
		{
			if ( call.Integer( 1 ) != 0 )
			{
				api.ReportMissing( "drawing on several textures at once" );
				return;
			}

			lua.Surface.EndTarget();

			if ( call[2].Reference is LuaTexture target )
				lua.Surface.BeginTarget( target );
		} );
		add( "SetViewPort", call => lua.Surface.View = new ScreenRect( (float)call.Number( 1 ), (float)call.Number( 2 ), (float)call.Number( 3 ), (float)call.Number( 4 ) ) );

		add( "CapturePixels", _ =>
		{
			if ( lua.Surface.Target is { } target )
				lua.Screen.Refresh( target );
			else
				api.ReportMissing( "reading the screen's pixels" );
		} );
		api.Add( "render.GetSurfaceColor", call =>
		{
			// what covers the map is only known by its light, not by its colour
			var hit = lua.World.Trace( new TraceQuery( call.Vector( 1 ), call.Vector( 2 ), Vector.Zero, Vector.Zero, uint.MaxValue, false, _ => true ) );
			return call.Return( VectorApi.Make( api, hit.IsHit ? lua.World.GetLight( Vector.Lerp( call.Vector( 1 ), call.Vector( 2 ), hit.Fraction ) + hit.Normal ) : Vector.Zero ) );
		} );
		api.Add( "render.ReadPixel", call =>
		{
			var colour = lua.Surface.Target is { } target ? lua.Screen.GetPixel( target, call.Integer( 1 ), call.Integer( 2 ) ) : default;
			return call.Return( [colour.Red, colour.Green, colour.Blue, colour.Alpha] );
		} );
		api.Add( "render.Capture", call =>
		{
			if ( lua.Surface.Target is not { } target )
			{
				api.ReportMissing( "taking pictures of the screen" );
				return call.Return( LuaValue.Nil );
			}

			var request = call.Table( 1 );

			int Read( string key, int standard )
			{
				return request[key].TryNumber( out var number ) ? (int)number : standard;
			}

			var area = new ScreenRect( Read( "x", 0 ), Read( "y", 0 ), Read( "w", target.Width ), Read( "h", target.Height ) );
			var picture = lua.Screen.Capture( target, area, request["format"].String?.Text.ToLowerInvariant() ?? "", Read( "quality", DEFAULT_QUALITY ) );
			return call.Return( picture is null ? LuaValue.Nil : System.Text.Encoding.Latin1.GetString( picture ) );
		} );
	}

	// covers an area with the material drawing in the world uses
	private void DrawQuad( ScreenRect area )
	{
		if ( lua.Surface.Canvas is not { } canvas || lua.Stage.Material is not { } material )
			return;

		if ( ScreenFilterApi.Read( lua, material ) is { } filter )
			canvas.DrawFilter( area, filter );
		else
			canvas.DrawTexture( material, area, 0, 0, 1, 1, 0, material.Colour );
	}

	private void Copy( LuaTexture source, LuaTexture target )
	{
		if ( source is null )
			return;

		var material = new LuaMaterial { Name = "copy" };
		material.Values["$basetexture"] = source;
		lua.Surface.BeginTarget( target );
		lua.Surface.Canvas?.Clear( default );
		lua.Surface.Canvas?.DrawTexture( material, lua.Surface.Whole, 0, 0, 1, 1, 0, new Paint( FULL, FULL, FULL ) );
		lua.Surface.EndTarget();
	}

	// adds pictures of the world from elsewhere, and how the camera turns places into those on the screen
	private void AddCameras( LuaApi api )
	{
		api.Add( "render.RenderView", call =>
		{
			var view = call[1].Table ?? new LuaTable();
			var whole = lua.Surface.Whole;
			lua.Surface.Canvas?.DrawView( lua.Stage.ReadCamera( view, whole ) );
			return call.Return();
		} );
		api.Add( "cam.GetViewMatrix", call =>
		{
			var eyes = lua.Stage.GetEyes();
			var (forward, left, up) = SourceMath.GetAxes( eyes.Angles );
			return call.Return( SurfaceApi.ToMatrix( api, new Matrix4x4(
				-left.X, up.X, -forward.X, 0,
				-left.Y, up.Y, -forward.Y, 0,
				-left.Z, up.Z, -forward.Z, 0,
				Vector.Dot( left, eyes.Position ), -Vector.Dot( up, eyes.Position ), Vector.Dot( forward, eyes.Position ), 1 ) ) );
		} );
		api.Add( "cam.GetProjectionMatrix", call =>
		{
			var eyes = lua.Stage.GetEyes();
			var across = 1 / MathF.Tan( SourceMath.ToRadians( eyes.FieldOfView ) / 2 );
			return call.Return( SurfaceApi.ToMatrix( api, new Matrix4x4(
				across, 0, 0, 0,
				0, across * eyes.Area.Width / eyes.Area.Height, 0, 0,
				0, 0, FAR / (NEAR - FAR), -1,
				0, 0, NEAR * FAR / (NEAR - FAR), 0 ) ) );
		} );

		// the game shakes the view by itself
		api.Add( "cam.ApplyShake", call => call.Return() );
	}

	private static CanvasBlend FindBlend( int own, int behind )
	{
		return (own, behind) switch
		{
			(BEHIND, ZERO) or (ZERO, OWN) => CanvasBlend.Multiply,
			(ONE, INVERSE_ALPHA) => CanvasBlend.Premultiplied,
			(_, ONE) => CanvasBlend.Add,
			_ => CanvasBlend.Usual
		};
	}
}
