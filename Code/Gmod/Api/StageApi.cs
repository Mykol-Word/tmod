using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

// the parts of gmod's render, cam and mesh libraries that draw in the world
public sealed class StageApi
{
	private const int FULL = 255;
	private const int MESH = 28;
	private const int MAX_CORNERS = 300_000;
	private const int FACE_CORNERS = 6;
	private const int MAX_ROUNDNESS = 50;
	private const int WIRE_SIDES = 16;
	private const float LINE_WIDTH = 0.0016f;

	private enum Primitive
	{
		Points,
		Lines,
		Triangles,
		TriangleStrip,
		LineStrip,
		LineLoop,
		Polygon,
		Quads
	}

	// the corners of a box as the ends of its three sides, and the four corners of each of its faces
	private static readonly int[][] BOX_FACES = [[0, 2, 3, 1], [4, 5, 7, 6], [0, 1, 5, 4], [2, 6, 7, 3], [0, 4, 6, 2], [1, 3, 7, 5]];
	private static readonly (int From, int To)[] BOX_EDGES = [(0, 1), (0, 2), (0, 4), (1, 3), (1, 5), (2, 3), (2, 6), (3, 7), (4, 5), (4, 6), (5, 7), (6, 7)];

	private readonly ClientLua lua;
	private readonly Stack<(IStage Stage, StageCamera Camera)> outer = new();
	private readonly Stack<Action> endings = new();
	private readonly List<StageCorner> beam = new();
	private readonly List<StageCorner> shape = new();

	// the corners of the shape being drawn, in room that is used again
	private StageCorner[] ready = [];
	private readonly LuaMaterial plain = new() { Name = "plain" };

	private LuaMaterial material;
	private readonly Dictionary<int, LuaMaterial> override_materials = new();
	private LuaMaterial override_material;
	private LuaMesh target_mesh;
	private Primitive primitive;
	private StageCorner corner;
	private Vector tint = Vector.One;
	private float blend = 1;
	private bool ignores_depth;
	private int drawn_corners;
	private (Vector Angles, (Vector Forward, Vector Left, Vector Up) Ways) axes = (default, SourceMath.GetAxes( default ));

	// what is drawn in right now, or null while nothing in the world may be
	public IStage Stage { get; private set; }
	public StageCamera Camera { get; private set; }

	// what everything drawn in the world is covered with
	public LuaMaterial Material => material;

	public StageApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		material = plain;

		void AddState( string address, Action<LuaCall> change )
		{
			api.Add( address, call =>
			{
				change( call );
				return call.Return();
			} );
		}

		// adds a function that draws, which does nothing outside of the hooks for that
		void AddDraw( string address, Action<LuaCall> draw )
		{
			AddState( address, call =>
			{
				if ( Stage is not null )
					draw( call );
			} );
		}

		AddState( "render.SetMaterial", call => material = call.Object<LuaMaterial>( 1, "IMaterial" ) );
		AddState( "cam.IgnoreZ", call => ignores_depth = call[1].IsTrue );
		AddState( "render.SetBlend", call => blend = Math.Clamp( (float)call.Number( 1 ), 0, 1 ) );
		api.Add( "render.GetBlend", call => call.Return( blend ) );
		AddState( "render.SetColorModulation", call => tint = new Vector( (float)call.Number( 1 ), (float)call.Number( 2 ), (float)call.Number( 3 ) ) );
		api.Add( "render.GetColorModulation", call => call.Return( tint.X, tint.Y, tint.Z ) );

		foreach ( var name in new[] { "render.MaterialOverride", "render.ModelMaterialOverride" } )
		{
			AddState( name, call => override_material = call[1].Reference as LuaMaterial );
		}

		AddState( "render.MaterialOverrideByIndex", call =>
		{
			if ( call[1].IsNil )
				override_materials.Clear();
			else if ( call[2].Reference is LuaMaterial cover )
				override_materials[call.Integer( 1 )] = cover;
			else
				override_materials.Remove( call.Integer( 1 ) );
		} );

		AddDraw( "render.DrawLine", call => DrawLine( call.Vector( 1 ), call.Vector( 2 ), ReadColour( call, 3 ), !call[4].IsTrue ) );
		AddDraw( "render.DrawBeam", call =>
		{
			var (start, end, width) = (call.Vector( 1 ), call.Vector( 2 ), (float)call.Number( 3 ));
			beam.Clear();
			beam.Add( new StageCorner( start, width, (float)call.Number( 4, 0 ), ReadColour( call, 6 ) ) );
			beam.Add( new StageCorner( end, width, (float)call.Number( 5, 1 ), ReadColour( call, 6 ) ) );
			DrawBeam();
		} );
		AddState( "render.StartBeam", _ => beam.Clear() );
		AddState( "render.AddBeam", call =>
		{
			if ( beam.Count < MAX_CORNERS )
				beam.Add( new StageCorner( call.Vector( 1 ), (float)call.Number( 2 ), (float)call.Number( 3 ), ReadColour( call, 4 ) ) );
		} );
		AddDraw( "render.EndBeam", _ => DrawBeam() );
		AddDraw( "render.DrawSprite", call =>
		{
			var (_, left, up) = SourceMath.GetAxes( Camera.Angles );
			AddQuad( call.Vector( 1 ), -left * (float)call.Number( 2 ) / 2, -up * (float)call.Number( 3 ) / 2, ReadColour( call, 4 ) );
			Finish();
		} );
		AddDraw( "render.DrawQuad", call =>
		{
			var colour = ReadColour( call, 5 );
			AddFace( call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), call.Vector( 4 ), colour );
			Finish();
		} );

		foreach ( var name in new[] { "render.DrawQuadEasy", "mesh.QuadEasy" } )
		{
			AddState( name, call =>
			{
				var is_mesh = name.StartsWith( "mesh" );
				var angles = SourceMath.GetAngles( call.Vector( 2 ) );
				var (_, left, up) = SourceMath.GetAxes( angles );
				var (sin, cos) = MathF.SinCos( is_mesh ? 0 : SourceMath.ToRadians( (float)call.Number( 6, 0 ) ) );
				var across = (left * cos + up * sin) * (float)call.Number( 3 ) / 2;
				var down = (left * sin - up * cos) * (float)call.Number( 4 ) / 2;
				AddQuad( call.Vector( 1 ), across, down, is_mesh ? corner.Colour : ReadColour( call, 5 ) );

				if ( !is_mesh )
					Finish();
			} );
		}

		AddDraw( "render.DrawBox", call =>
		{
			var corners = GetBox( call.Vector( 1 ), call.Angle( 2 ), call.Vector( 3 ), call.Vector( 4 ) );
			var colour = ReadColour( call, 5 );

			foreach ( var face in BOX_FACES )
			{
				AddFace( corners[face[0]], corners[face[1]], corners[face[2]], corners[face[3]], colour );
			}

			Finish();
		} );
		AddDraw( "render.DrawWireframeBox", call => DrawEdges( call.Vector( 1 ), call.Angle( 2 ), call.Vector( 3 ), call.Vector( 4 ), ReadColour( call, 5 ), !call[6].IsTrue ) );
		AddDraw( "render.DrawSphere", call => DrawSphere( call, false ) );
		AddDraw( "render.DrawWireframeSphere", call => DrawSphere( call, true ) );

		AddCameras( api, AddState );
		AddMeshes( api, AddState );

		AddState( "Entity:DrawModel", call => DrawModel( call.Entity( 1 ) ) );
	}

	// adds what changes where drawing goes
	private void AddCameras( LuaApi api, Action<string, Action<LuaCall>> add )
	{
		add( "cam.Start3D2D", call =>
		{
			var (position, angles) = (call.Vector( 1 ), call.Angle( 2 ));
			var is_seen = Vector.Dot( Camera.Position - position, SourceMath.GetAxes( angles ).Up ) > 0;
			lua.Surface.Begin( is_seen ? Stage?.AddPlane( position, angles, (float)call.Number( 3 ) ) : null, null );
			endings.Push( lua.Surface.End );
		} );
		add( "cam.Start", call =>
		{
			var view = call.Table( 1 );

			if ( view["type"].String?.Text == "2D" )
			{
				lua.Surface.Begin( lua.Surface.Canvas, lua.Surface.Whole );
				endings.Push( lua.Surface.End );
				return;
			}

			BeginCamera( ReadCamera( view, lua.Surface.Whole ) );
			endings.Push( End );
		} );

		add( "cam.StartOrthoView", call =>
		{
			BeginCamera( GetEyes() with { FlatHeight = MathF.Abs( (float)(call.Number( 4 ) - call.Number( 2 )) ) } );
			endings.Push( End );
		} );

		foreach ( var name in new[] { "cam.End3D", "cam.End2D", "cam.End3D2D", "cam.End", "cam.EndOrthoView" } )
		{
			add( name, _ =>
			{
				if ( endings.TryPop( out var end ) )
					end();
			} );
		}

		api.Add( "Global.EyePos", call => call.Return( VectorApi.Make( api, GetEyes().Position ) ) );
		api.Add( "Global.MainEyePos", call => call.Return( VectorApi.Make( api, lua.World.Eyes.Position ) ) );
		api.Add( "Global.EyeAngles", call => call.Return( AngleApi.Make( api, GetEyes().Angles ) ) );
		api.Add( "Global.MainEyeAngles", call => call.Return( AngleApi.Make( api, lua.World.Eyes.Angles ) ) );
		api.Add( "Global.RenderAngles", call => call.Return( AngleApi.Make( api, lua.World.Eyes.Angles ) ) );
		api.Add( "Global.EyeVector", call => call.Return( VectorApi.Make( api, SourceMath.GetAxes( GetEyes().Angles ).Forward ) ) );
		api.Add( "render.GetViewSetup", call =>
		{
			var eyes = GetEyes();
			return call.Return( new LuaTable
			{
				["origin"] = VectorApi.Make( api, eyes.Position ),
				["angles"] = AngleApi.Make( api, eyes.Angles ),
				["fov"] = eyes.FieldOfView,
				["fov_unscaled"] = lua.World.Eyes.FieldOfView,
				["x"] = eyes.Area.X,
				["y"] = eyes.Area.Y,
				["width"] = eyes.Area.Width,
				["height"] = eyes.Area.Height,
				["aspect"] = eyes.Area.Width / eyes.Area.Height
			} );
		} );
		api.Add( "Vector:ToScreen", call =>
		{
			var (x, y, is_visible) = ToScreen( call.Vector( 1 ) );
			return call.Return( new LuaTable( 0, 3 ) { ["x"] = x, ["y"] = y, ["visible"] = is_visible } );
		} );
	}

	// adds shapes that are given corner by corner
	private void AddMeshes( LuaApi api, Action<string, Action<LuaCall>> add )
	{
		api.AddClass( "IMesh", MESH );
		api.Add( "Global.Mesh", call => call.Return( new LuaMesh { Meta = api.GetClass( "IMesh" ) } ) );
		api.Add( "IMesh:IsValid", call => call.Return( call.Object<LuaMesh>( 1, "IMesh" ).IsValid ) );
		add( "IMesh:Destroy", call => (call.Object<LuaMesh>( 1, "IMesh" ).IsValid, call.Object<LuaMesh>( 1, "IMesh" ).Corners) = (false, []) );
		add( "IMesh:Draw", call =>
		{
			var mesh = call.Object<LuaMesh>( 1, "IMesh" );

			if ( DrawMesh( mesh ) )
				return;

			shape.AddRange( mesh.Corners.AsSpan( 0, Math.Clamp( MAX_CORNERS - shape.Count, 0, mesh.Corners.Length ) ) );
			Finish();
		} );
		add( "IMesh:BuildFromTriangles", call =>
		{
			var list = call.Table( 2 );
			var corners = new StageCorner[Math.Min( list.Length, MAX_CORNERS ) / 3 * 3];

			for ( var i = 0; i < corners.Length; i++ )
			{
				if ( list[i + 1].Table is not { } vertex || vertex["pos"].Reference is not LuaVector position )
					return;

				var colour = vertex["color"].Table is { } table ? SurfaceApi.ReadColour( table ) : new Paint( FULL, FULL, FULL );
				corners[i] = new StageCorner( position.Value, vertex["u"].TryNumber( out var u ) ? (float)u : 0, vertex["v"].TryNumber( out var v ) ? (float)v : 0, colour );
			}

			call.Object<LuaMesh>( 1, "IMesh" ).Corners = corners;
		} );

		add( "mesh.Begin", call =>
		{
			var first = call[1].Reference is LuaMesh ? 2 : 1;
			target_mesh = call[1].Reference as LuaMesh;
			primitive = (Primitive)call.Integer( first );
			beam.Clear();
			shape.Clear();
			corner = new StageCorner( default, 0, 0, new Paint( FULL, FULL, FULL ) );
		} );
		add( "mesh.Position", call => corner = corner with { Position = call.Vector( 1 ) } );
		add( "mesh.Color", call => corner = corner with { Colour = SurfaceApi.ReadColour( call, 1 ) } );
		add( "mesh.TexCoord", call =>
		{
			if ( call.Integer( 1 ) == 0 )
				corner = corner with { U = (float)call.Number( 2 ), V = (float)call.Number( 3, 0 ) };
		} );
		add( "mesh.AdvanceVertex", _ =>
		{
			if ( beam.Count < MAX_CORNERS )
				beam.Add( corner );
		} );
		add( "mesh.Quad", call => AddFace( call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), call.Vector( 4 ), SurfaceApi.ReadColour( call, 5 ) ) );
		api.Add( "mesh.VertexCount", call => call.Return( beam.Count ) );
		add( "mesh.End", _ => EndMesh() );

		// what these say about light has no use while everything drawn by lua is evenly lit
		foreach ( var name in new[] { "Normal", "TangentS", "TangentT", "UserData", "Specular", "BoneData" } )
		{
			add( $"mesh.{name}", _ => { } );
		}
	}

	// returns the camera a table describes, which is the player's in all that it leaves out
	public StageCamera ReadCamera( LuaTable view, ScreenRect whole )
	{
		var eyes = GetEyes();

		float Read( string key, float standard )
		{
			return view[key].TryNumber( out var number ) ? (float)number : standard;
		}

		return new StageCamera(
			view["origin"].Reference is LuaVector origin ? origin.Value : eyes.Position,
			view["angles"].Reference is LuaVector angles ? angles.Value : eyes.Angles,
			Read( "fov", eyes.FieldOfView ),
			new ScreenRect( Read( "x", 0 ), Read( "y", 0 ), Read( "w", whole.Width ), Read( "h", whole.Height ) ) )
		{
			FlatHeight = view["ortho"].Table is { } flat ? MathF.Abs( (float)(flat["bottom"].Number - flat["top"].Number) ) : 0
		};
	}

	// draws in a world until its end, as seen from where the player looks
	public void Draw( IStage stage, Action draw )
	{
		Begin( stage, GetEyes() );
		drawn_corners = 0;
		draw();

		// scripts that fail leave things on
		material = plain;
		override_material = null;
		override_materials.Clear();
		ignores_depth = false;
		tint = Vector.One;
		blend = 1;

		while ( endings.TryPop( out var end ) )
		{
			end();
		}

		End();
	}

	// draws an entity's model where it is, in the look lua chose
	public void DrawModel( LuaEntity entity )
	{
		if ( Stage is null || !IsSeen() )
			return;

		var (position, angles) = lua.GetPlace( entity );
		var colour = EntityApi.GetColour( entity );

		byte Mix( int shift, float amount )
		{
			return (byte)Math.Clamp( (colour >> shift & FULL) * amount, 0, FULL );
		}

		var paint = new Paint( Mix( 0, tint.X ), Mix( 8, tint.Y ), Mix( 16, tint.Z ), Mix( 24, blend ) );
		var look = override_material ?? (EntityApi.GetMaterial( lua, entity ) is { Length: > 0 } name ? lua.Materials.Find( name ) : null);
		Stage.DrawModel( new StageModel( entity, position, angles, (float)EntityApi.GetNumber( entity, "m_flModelScale", false, 1 ), paint, look )
		{
			Materials = override_materials,
			Cut = lua.Render.Cuts.Count > 0 ? lua.Render.Cuts[^1] : entity.IsCut ? entity.Cut : null
		} );
	}

	// returns which way the camera looks, and what is left and up of that
	private (Vector Forward, Vector Left, Vector Up) GetAxes()
	{
		if ( axes.Angles != Camera.Angles )
			axes = (Camera.Angles, SourceMath.GetAxes( Camera.Angles ));

		return axes.Ways;
	}

	// returns false if a ball is behind the camera or beside what it sees
	public bool IsInView( Vector middle, float radius )
	{
		if ( Camera.FlatHeight > 0 )
			return true;

		var (forward, left, up) = GetAxes();
		var way = middle - Camera.Position;
		var depth = Vector.Dot( way, forward );

		if ( depth < -radius )
			return false;

		// how far the camera sees to the side of something, with the slant of the view's edge
		var across = MathF.Tan( SourceMath.ToRadians( Camera.FieldOfView ) / 2 );
		var side = MathF.Max( depth, 0 ) * across + radius * MathF.Sqrt( 1 + across * across );
		return MathF.Abs( Vector.Dot( way, left ) ) <= side && MathF.Abs( Vector.Dot( way, up ) ) <= side;
	}

	// returns false if stencils keep what is drawn now from being seen, of which only that is known in the world
	private bool IsSeen()
	{
		if ( lua.Surface.HidesColour || lua.Surface.Stencil is { Test: StencilTest.Never } )
			return false;

		if ( lua.Surface.Stencil is not null )
			lua.Api.ReportMissing( "stencils in the world" );

		return true;
	}

	// returns how many pixels wide a ball looks
	public float GetPixels( Vector middle, float radius )
	{
		var eyes = GetEyes();
		var depth = Vector.Dot( middle - eyes.Position, SourceMath.GetAxes( eyes.Angles ).Forward );
		return depth <= 0 ? 0 : radius / (depth * MathF.Tan( SourceMath.ToRadians( eyes.FieldOfView ) / 2 )) * eyes.Area.Width;
	}

	// returns where the player looks from right now, which lua can change for a while
	public StageCamera GetEyes()
	{
		if ( Stage is not null )
			return Camera;

		var (position, angles, field) = lua.World.Eyes;
		var aspect = (float)lua.Screen.Width / lua.Screen.Height;
		return new StageCamera( position, angles, ClientLua.Widen( field, aspect ), new ScreenRect( 0, 0, lua.Screen.Width, lua.Screen.Height ) );
	}

	// returns where on the screen a place in the world is
	public (float X, float Y, bool IsVisible) ToScreen( Vector point )
	{
		var eyes = GetEyes();
		var (forward, left, up) = SourceMath.GetAxes( eyes.Angles );
		var way = point - eyes.Position;
		var depth = Vector.Dot( way, forward );
		var reach = MathF.Tan( SourceMath.ToRadians( eyes.FieldOfView ) / 2 ) * MathF.Max( MathF.Abs( depth ), 0.001f );
		var x = eyes.Area.X + (1 - Vector.Dot( way, left ) / reach) * eyes.Area.Width / 2;
		var y = eyes.Area.Y + (eyes.Area.Height - Vector.Dot( way, up ) / reach * eyes.Area.Width) / 2;
		return (MathF.Floor( x ), MathF.Floor( y ), depth > 0 && eyes.Area.Contains( x, y ));
	}

	// starts drawing with a camera of lua's own, which is seen on what is drawn flat unless that is the world itself
	private void BeginCamera( StageCamera camera )
	{
		var is_apart = Stage is null || lua.Surface.HasTarget;
		Begin( is_apart ? lua.Surface.Canvas?.BeginStage( camera ) : Stage, camera );
	}

	private void Begin( IStage stage, StageCamera camera )
	{
		outer.Push( (Stage, Camera) );
		(Stage, Camera) = (stage, camera);
	}

	private void End()
	{
		(Stage, Camera) = outer.Pop();
	}

	// draws an image that faces the player
	public void DrawSprite( LuaMaterial look, Vector position, float width, float height, Paint colour )
	{
		var (_, left, up) = GetAxes();

		if ( colour.Alpha == 0 || !IsInView( position, (width + height) / 2 ) )
			return;

		var old = material;
		material = look;
		AddQuad( position, -left * width / 2, -up * height / 2, colour );
		Finish();
		material = old;
	}

	// draws a strip through points, whose u is how wide it is there
	public void DrawBeam( LuaMaterial look, List<StageCorner> points )
	{
		var old = material;
		material = look;
		beam.Clear();
		beam.AddRange( points );
		DrawBeam();
		material = old;
	}

	// draws a thin line, which can show through everything in front of it
	public void DrawLine( Vector start, Vector end, Paint colour, bool ignores )
	{
		var (old_material, old_ignores) = (material, ignores_depth);
		(material, ignores_depth) = (plain, ignores_depth || ignores);
		beam.Clear();
		beam.Add( new StageCorner( start, Vector.Distance( start, Camera.Position ) * LINE_WIDTH, 0, colour ) );
		beam.Add( new StageCorner( end, Vector.Distance( end, Camera.Position ) * LINE_WIDTH, 1, colour ) );
		DrawBeam();
		(material, ignores_depth) = (old_material, old_ignores);
	}

	// draws a strip through the listed points, whose u is how wide it is there, turned towards the player
	private void DrawBeam()
	{
		if ( beam.Count < 2 )
		{
			beam.Clear();
			return;
		}

		var high = GetSide( 0 );
		shape.EnsureCapacity( shape.Count + (beam.Count - 1) * FACE_CORNERS );

		for ( var i = 0; i + 1 < beam.Count; i++ )
		{
			var (from, to) = (beam[i], beam[i + 1]);
			var low = high;
			high = GetSide( i + 1 );
			var a = new StageCorner( from.Position - low, 0, from.V, from.Colour );
			var b = new StageCorner( from.Position + low, 1, from.V, from.Colour );
			var c = new StageCorner( to.Position + high, 1, to.V, to.Colour );
			var d = new StageCorner( to.Position - high, 0, to.V, to.Colour );
			shape.Add( a );
			shape.Add( b );
			shape.Add( c );
			shape.Add( a );
			shape.Add( c );
			shape.Add( d );
		}

		beam.Clear();
		Finish();
	}

	// returns half the width of a beam at one of its points, across both the beam and the view
	private Vector GetSide( int index )
	{
		var point = beam[index];
		var along = beam[Math.Min( index + 1, beam.Count - 1 )].Position - beam[Math.Max( index - 1, 0 )].Position;
		return SourceMath.Normalize( Vector.Cross( along, Camera.Position - point.Position ) ) * point.U / 2;
	}

	private void DrawSphere( LuaCall call, bool is_wire )
	{
		var (middle, radius) = (call.Vector( 1 ), (float)call.Number( 2 ));
		var around = Math.Clamp( call.Integer( 3, WIRE_SIDES ), 3, MAX_ROUNDNESS );
		var down = Math.Clamp( call.Integer( 4, WIRE_SIDES ), 2, MAX_ROUNDNESS );
		var colour = ReadColour( call, 5 );

		Vector Point( int column, int row )
		{
			var (turn_sin, turn_cos) = MathF.SinCos( MathF.Tau * column / around );
			var (sin, cos) = MathF.SinCos( MathF.PI * row / down );
			return middle + new Vector( turn_cos * sin, turn_sin * sin, cos ) * radius;
		}

		for ( var column = 0; column < around; column++ )
		{
			for ( var row = 0; row < down; row++ )
			{
				if ( is_wire )
				{
					DrawLine( Point( column, row ), Point( column, row + 1 ), colour, !call[6].IsTrue );
					DrawLine( Point( column, row ), Point( column + 1, row ), colour, !call[6].IsTrue );
				}
				else
				{
					AddFace( Point( column, row ), Point( column, row + 1 ), Point( column + 1, row + 1 ), Point( column + 1, row ), colour );
				}
			}
		}

		if ( !is_wire )
			Finish();
	}

	// draws the edges of a turned box
	public void DrawEdges( Vector position, Vector angles, Vector mins, Vector maxs, Paint colour, bool ignores )
	{
		var corners = GetBox( position, angles, mins, maxs );

		foreach ( var (from, to) in BOX_EDGES )
		{
			DrawLine( corners[from], corners[to], colour, ignores );
		}
	}

	// draws the three circles around a sphere
	public void DrawRings( Vector middle, float radius, Paint colour, bool ignores )
	{
		for ( var i = 0; i < WIRE_SIDES; i++ )
		{
			var (sin, cos) = MathF.SinCos( MathF.Tau * i / WIRE_SIDES );
			var (next_sin, next_cos) = MathF.SinCos( MathF.Tau * (i + 1) / WIRE_SIDES );
			DrawLine( middle + new Vector( cos, sin, 0 ) * radius, middle + new Vector( next_cos, next_sin, 0 ) * radius, colour, ignores );
			DrawLine( middle + new Vector( cos, 0, sin ) * radius, middle + new Vector( next_cos, 0, next_sin ) * radius, colour, ignores );
			DrawLine( middle + new Vector( 0, cos, sin ) * radius, middle + new Vector( 0, next_cos, next_sin ) * radius, colour, ignores );
		}
	}

	// returns the corners of a turned box
	private static Vector[] GetBox( Vector position, Vector angles, Vector mins, Vector maxs )
	{
		return Enumerable.Range( 0, 8 ).Select( i => position + SourceMath.Rotate( new Vector( (i & 1) == 0 ? mins.X : maxs.X, (i & 2) == 0 ? mins.Y : maxs.Y, (i & 4) == 0 ? mins.Z : maxs.Z ), angles ) ).ToArray();
	}

	private void AddQuad( Vector middle, Vector across, Vector down, Paint colour )
	{
		AddFace( middle - across - down, middle + across - down, middle + across + down, middle - across + down, colour );
	}

	// adds a face with the whole texture on it, starting from its top left corner
	private void AddFace( Vector a, Vector b, Vector c, Vector d, Paint colour )
	{
		var (first, third) = (new StageCorner( a, 0, 0, colour ), new StageCorner( c, 1, 1, colour ));

		if ( shape.Count < MAX_CORNERS )
			shape.AddRange( [first, new StageCorner( b, 1, 0, colour ), third, first, third, new StageCorner( d, 0, 1, colour )] );
	}

	// turns the corners given since mesh.Begin into triangles
	private void EndMesh()
	{
		void AddTriangle( int a, int b, int c )
		{
			shape.AddRange( [beam[a], beam[b], beam[c]] );
		}

		var lines = new List<(StageCorner From, StageCorner To)>();

		switch ( primitive )
		{
			case Primitive.Triangles:
				shape.AddRange( beam.Take( beam.Count / 3 * 3 ) );
				break;
			case Primitive.TriangleStrip:
				for ( var i = 0; i + 2 < beam.Count; i++ )
				{
					AddTriangle( i, i + 1 + i % 2, i + 2 - i % 2 );
				}

				break;
			case Primitive.Polygon:
				for ( var i = 1; i + 1 < beam.Count; i++ )
				{
					AddTriangle( 0, i, i + 1 );
				}

				break;
			case Primitive.Quads:
				for ( var i = 0; i + 3 < beam.Count; i += 4 )
				{
					AddTriangle( i, i + 1, i + 2 );
					AddTriangle( i, i + 2, i + 3 );
				}

				break;
			case Primitive.Lines:
			case Primitive.LineStrip:
			case Primitive.LineLoop:
				for ( var i = 0; i + 1 < beam.Count; i += primitive == Primitive.Lines ? 2 : 1 )
				{
					lines.Add( (beam[i], beam[i + 1]) );
				}

				if ( primitive == Primitive.LineLoop && beam.Count > 2 )
					lines.Add( (beam[^1], beam[0]) );

				break;
		}

		beam.Clear();

		if ( target_mesh is not null )
		{
			target_mesh.Corners = shape.ToArray();
			shape.Clear();
		}
		else
		{
			Finish();
		}

		foreach ( var (from, to) in lines )
		{
			DrawLine( from.Position, to.Position, from.Colour, false );
		}
	}

	// draws a kept shape where it is, returning false if that takes its triangles
	private bool DrawMesh( LuaMesh mesh )
	{
		if ( Stage is null || shape.Count > 0 || lua.Render.Cuts.Count > 0 || drawn_corners + mesh.Corners.Length >= MAX_CORNERS || !IsSeen() )
			return false;

		if ( !Stage.DrawMesh( material == plain ? null : material, mesh, lua.Surface.Transform, ignores_depth || material.IgnoresDepth ) )
			return false;

		drawn_corners += mesh.Corners.Length;
		return true;
	}

	// draws the shape made so far
	private void Finish()
	{
		drawn_corners += shape.Count;

		if ( Stage is not null && shape.Count > 0 && drawn_corners < MAX_CORNERS && IsSeen() )
		{
			var transform = lua.Surface.Transform;

			if ( ready.Length < shape.Count )
				ready = new StageCorner[shape.Count * 2];

			shape.CopyTo( ready );
			var corners = ready.AsSpan( 0, shape.Count );

			if ( !transform.IsIdentity )
			{
				for ( var i = 0; i < corners.Length; i++ )
				{
					corners[i] = corners[i] with { Position = Vector.Transform( corners[i].Position, transform ) };
				}
			}

			foreach ( var cut in lua.Render.Cuts )
			{
				corners = CutOff( corners, cut );
			}

			if ( corners.Length > 0 )
				Stage.DrawTriangles( material == plain ? null : material, corners, ignores_depth || material.IgnoresDepth );
		}

		shape.Clear();
	}

	// returns the triangles that are left of others on the side of a plane that is seen
	private static StageCorner[] CutOff( ReadOnlySpan<StageCorner> corners, StageCut cut )
	{
		var result = new List<StageCorner>( corners.Length );
		var left = new List<StageCorner>( 4 );

		for ( var i = 0; i + 2 < corners.Length; i += 3 )
		{
			left.Clear();

			for ( var side = 0; side < 3; side++ )
			{
				var (from, to) = (corners[i + side], corners[i + (side + 1) % 3]);
				var before = Vector.Dot( from.Position, cut.Normal ) - cut.Distance;
				var after = Vector.Dot( to.Position, cut.Normal ) - cut.Distance;

				if ( before >= 0 )
					left.Add( from );

				if ( before >= 0 != after >= 0 )
					left.Add( Mix( from, to, before / (before - after) ) );
			}

			for ( var corner = 1; corner + 1 < left.Count; corner++ )
			{
				result.AddRange( [left[0], left[corner], left[corner + 1]] );
			}
		}

		return result.ToArray();
	}

	private static StageCorner Mix( StageCorner from, StageCorner to, float share )
	{
		byte Between( byte a, byte b )
		{
			return (byte)(a + (b - a) * share);
		}

		var (a, b) = (from.Colour, to.Colour);
		return new StageCorner( Vector.Lerp( from.Position, to.Position, share ), from.U + (to.U - from.U) * share, from.V + (to.V - from.V) * share, new Paint( Between( a.Red, b.Red ), Between( a.Green, b.Green ), Between( a.Blue, b.Blue ), Between( a.Alpha, b.Alpha ) ) );
	}

	// draws triangles of the game's own making with one of lua's materials
	public void DrawTriangles( LuaMaterial look, List<StageCorner> corners )
	{
		drawn_corners += corners.Count;

		if ( Stage is not null && corners.Count > 0 && drawn_corners < MAX_CORNERS )
			Stage.DrawTriangles( look, corners.ToArray(), look.IgnoresDepth );
	}

	private static Paint ReadColour( LuaCall call, int index )
	{
		return call[index].Table is { } table ? SurfaceApi.ReadColour( table ) : new Paint( FULL, FULL, FULL );
	}
}

// a shape lua made once to draw many times
public sealed class LuaMesh : LuaUserdata
{
	public StageCorner[] Corners { get; set; } = [];
	public bool IsValid { get; set; } = true;

	public override string Kind => "IMesh";
}
