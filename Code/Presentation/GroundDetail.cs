using System;
using System.Runtime.InteropServices;

// shows the grass and pebbles a map has on its ground, near whoever looks
public sealed class GroundDetail : Component
{
	public static readonly FadeRange USUAL_FADE = new( 800, 1200 );

	private const string SHADER = "shaders/ground_detail.shader";
	private const string STAND_IN = "textures/plants/tuft_color.png";
	private const string STANDARD = "detail/detailsprites";
	private const string SHOWN = "r_drawdetailprops";
	private const string REACH = "cl_detaildist";
	private const string FADE = "cl_detailfade";
	private const float PATCH = 1024;
	private const int SIDES = 3;

	// a corner of a picture, whose tangent says where it is from the place it stands on
	[StructLayout( LayoutKind.Sequential )]
	private struct Corner
	{
		[VertexLayout.Position]
		public Vector3 position;

		[VertexLayout.Normal]
		public Vector3 normal;

		[VertexLayout.Tangent]
		public Vector4 tangent;

		[VertexLayout.TexCoord]
		public Vector2 texcoord;
	}

	private readonly List<ModelRenderer> patches = new();
	private BspSky sky;
	private float most_reach;
	private float most_fade;

	// adds what a map or its miniature skybox room has on its ground
	public static void Add( GameObject target, IEnumerable<BspDetail> details, BspEntity world, BspEntity limits, BspSky sky, ContentMaterials materials )
	{
		var cards = details.ToList();

		if ( cards.Count == 0 )
			return;

		var name = world?.Get( "detailmaterial" ) is { Length: > 0 } own ? own.ToLowerInvariant() : STANDARD;
		var picture = materials.Find( name )?.GetTexture( "Color" );
		var material = Material.Create( "ground detail", SHADER );
		material.Set( "Color", picture ?? Texture.Load( STAND_IN ) );
		SourceSurface.LightByPlace( material );

		var shown = target.AddComponent<GroundDetail>();
		shown.sky = sky;
		shown.most_reach = limits?.Get( "fademaxdist" ).ToFloat( float.MaxValue ) ?? float.MaxValue;
		shown.most_fade = limits?.Get( "fademindist" ).ToFloat( float.MaxValue ) ?? float.MaxValue;

		// source measures how far down a picture is by its width
		var stretch = picture is null ? 1 : MathF.Max( 1, picture.Width / (float)picture.Height );

		foreach ( var patch in cards.GroupBy( card => (MathF.Floor( card.Position.X / PATCH ), MathF.Floor( card.Position.Y / PATCH )) ) )
		{
			var renderer = target.AddComponent<ModelRenderer>( false );
			renderer.Model = Model.Builder.WithName( "ground detail" ).AddMesh( MakeMesh( patch, material, picture is null, stretch ) ).Create();
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			shown.patches.Add( renderer );
		}
	}

	protected override void OnPreRender()
	{
		if ( ServerSession.Lua?.Lua.ConVars is not { } settings || !ServerSession.Player.IsValid() )
			return;

		var reach = settings.GetNumber( SHOWN ) == 0 ? 0 : MathF.Min( settings.GetNumber( REACH ), most_reach );
		var fade = MathF.Min( settings.GetNumber( FADE ), most_fade );
		var camera = ServerSession.Player.Scene.Camera.WorldPosition;
		var eyes = sky is null ? camera : (Vector3)sky.Origin + camera / sky.Scale;

		foreach ( var patch in patches )
		{
			patch.Enabled = patch.Model.Bounds.ClosestPoint( eyes ).Distance( eyes ) < reach;

			if ( patch.Enabled )
				patch.Attributes.Set( "DetailFade", new Vector2( reach - fade, reach ) );
		}
	}

	private static Mesh MakeMesh( IEnumerable<BspDetail> cards, Material material, bool is_stand_in, float stretch )
	{
		var corners = new List<Corner>();

		foreach ( var card in cards )
		{
			AddCard( corners, card, is_stand_in, stretch );
		}

		var indices = Enumerable.Range( 0, corners.Count / 4 ).SelectMany( i => new[] { 0, 1, 2, 0, 2, 3 }.Select( corner => i * 4 + corner ) ).ToList();
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( corners.Count, corners );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = BBox.FromPoints( corners.Select( corner => corner.position ) ).Grow( corners.Max( corner => ((Vector3)corner.tangent).Length ) );
		return mesh;
	}

	// adds the one, two or three pictures something is made of
	private static void AddCard( List<Corner> corners, BspDetail card, bool is_stand_in, float stretch )
	{
		var (high, low) = ((Vector2)card.Picture.High * card.Scale, (Vector2)card.Picture.Low * card.Scale);
		var (left, right) = (is_stand_in ? 0 : card.Picture.LowPlace.X, is_stand_in ? 1 : card.Picture.HighPlace.X);
		var (top, bottom) = (is_stand_in ? 0 : card.Picture.HighPlace.Y * stretch, is_stand_in ? 1 : card.Picture.LowPlace.Y * stretch);
		var turn = Rotation.From( card.Angles.X, card.Angles.Y, card.Angles.Z );

		void AddPicture( Vector3 middle, Vector3 across, Vector3 up, float facing )
		{
			void AddCorner( float x, float y, float u, float v )
			{
				corners.Add( new Corner { position = card.Position, normal = Vector3.Up, tangent = new Vector4( middle + across * x + up * y, facing ), texcoord = new Vector2( u, v ) } );
			}

			AddCorner( high.x, high.y, left, top );
			AddCorner( high.x, low.y, left, bottom );
			AddCorner( low.x, low.y, right, bottom );
			AddCorner( low.x, high.y, right, top );
		}

		switch ( card.Shape )
		{
			case DetailShape.Cross:
				AddPicture( Vector3.Zero, turn.Right, turn.Up, 0 );
				AddPicture( Vector3.Zero, turn.Forward, turn.Up, 0 );
				break;
			case DetailShape.Triangle:
				for ( var side = 0; side < SIDES; side++ )
				{
					var way = turn * Rotation.From( card.Lean, side * 360f / SIDES, 0 );
					AddPicture( way.Forward * card.Spread * (low.x - high.x), way.Right, way.Up, 0 );
				}

				break;
			case DetailShape.Card when card.Facing == DetailFacing.Fixed:
				AddPicture( Vector3.Zero, turn.Right, turn.Up, 0 );
				break;
			case DetailShape.Card:
				AddPicture( Vector3.Zero, Vector3.Forward, Vector3.Left, (float)card.Facing );
				break;
		}
	}
}
