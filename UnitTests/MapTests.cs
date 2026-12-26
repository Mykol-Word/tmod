using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vector = System.Numerics.Vector3;

[TestClass]
public class MapTests
{
	[TestMethod]
	public void EntityTextBecomesKeys()
	{
		var entities = BspEntity.ParseAll( "{\n\"classname\" \"light\"\n\"origin\" \"1 -2.5 3\"\n}\n{\n\"classname\" \"a{b}\"\n}\n\0" );
		Assert.AreEqual( 2, entities.Count );
		Assert.AreEqual( -2.5f, entities[0].Origin.Y );
		Assert.AreEqual( "a{b}", entities[1].ClassName );
		Assert.AreEqual( "", entities[1].Get( "missing" ) );
	}

	[TestMethod]
	public void MalformedMapsAreRefused()
	{
		Assert.ThrowsException<InvalidDataException>( () => new BspFile( new byte[2000] ) );
		Assert.ThrowsException<InvalidDataException>( () => BspFile.GetHash( new byte[2000] ) );
		Assert.ThrowsException<InvalidDataException>( () => BspEntity.ParseAll( "\"stray\"" ) );
	}

	[TestMethod]
	public void PathsCannotLeaveTheirFolder()
	{
		Assert.AreEqual( "maps/gm_construct.bsp", ContentPath.Clean( "maps\\GM_Construct.bsp" ) );

		foreach ( var path in new[] { "../a", "a/../b", "c:/a", "/a", "a//b", "", "a/..", "a\0b", "a/. /b" } )
		{
			Assert.ThrowsException<ArgumentException>( () => ContentPath.Clean( path ), path );
		}
	}

	[TestMethod]
	public void RaysHitTerrainFromItsFrontWhereverTheyMeetIt()
	{
		var terrain = ConvexShape.FromTriangle( new Vector( 466.00012f, 746, -149.51967f ), new Vector( 588.0294f, 746.0463f, -149.60698f ), new Vector( 466.00104f, 923.0016f, -150.1981f ), 1 );

		for ( var i = 0; i < 1000; i++ )
		{
			var place = new Vector( 470 + i % 25 * 2, 750 + i / 25 * 2, 0 );
			var (above, below) = (place - Vector.UnitZ * 50, place - Vector.UnitZ * 300);
			var (down, up) = (new MoveTrace( below ), new MoveTrace( above ));
			terrain.Clip( ref down, above, below, Vector.Zero );
			terrain.Clip( ref up, below, above, Vector.Zero );
			Assert.AreEqual( 0.4f, down.Fraction, 0.01f, $"{place}" );
			Assert.IsTrue( down.IsTerrain );
			Assert.AreEqual( 1, up.Fraction );
		}
	}

	[TestMethod]
	public void RaysFindTheNearestTriangle()
	{
		// many walls one behind the other, so the tree has to split them
		var corners = Enumerable.Range( 1, 200 ).SelectMany( i => new[] { new Vector( i * 10, -5, -5 ), new Vector( i * 10, 5, -5 ), new Vector( i * 10, 0, 5 ) } ).ToArray();
		var tree = new RayTree( corners );

		Assert.AreEqual( 10, tree.Trace( Vector.Zero, Vector.UnitX, 5000 ).Value.Distance, 0.001f );
		Assert.AreEqual( 199, tree.Trace( new Vector( 3000, 0, 0 ), -Vector.UnitX, 5000 ).Value.Triangle );
		Assert.IsNull( tree.Trace( Vector.Zero, Vector.UnitX, 9 ) );
		Assert.IsNull( tree.Trace( new Vector( 0, 20, 0 ), Vector.UnitX, 5000 ) );
	}

	[TestMethod]
	public void OverlaysAreCutToWhatTheyCover()
	{
		var wall = new BspSurface();
		var places = new[] { (0, 0), (0, 10), (10, 10), (10, 0) };
		wall.Vertices.AddRange( places.Select( place => new BspVertex( new Vector( place.Item1, place.Item2, 0 ), Vector.UnitZ, Vector.UnitX, 1, 0, 0, 0, place.Item1, place.Item2 ) ) );
		wall.Indices.AddRange( [0, 1, 2, 0, 2, 3] );

		// half of the picture hangs over the wall's edge
		var corners = new[] { new Vector( 5, 0, 0 ), new Vector( 5, 10, 0 ), new Vector( 15, 10, 0 ), new Vector( 15, 0, 0 ) };
		var shape = new OverlayShape( corners, [(0, 1), (0, 0), (1, 0), (1, 1)], Vector.UnitZ, 0.5f );
		var result = new BspSurface();
		shape.Cover( wall, result );

		var area = Enumerable.Range( 0, result.Indices.Count / 3 ).Sum( i =>
		{
			var (a, b, c) = (result.Vertices[result.Indices[i * 3]], result.Vertices[result.Indices[i * 3 + 1]], result.Vertices[result.Indices[i * 3 + 2]]);
			return Vector.Cross( b.Position - a.Position, c.Position - a.Position ).Z / 2;
		} );

		// the wall's triangles turn the same way as before
		Assert.AreEqual( -50, area, 0.01f );

		foreach ( var vertex in result.Vertices )
		{
			Assert.AreEqual( (vertex.Position.X - 5) / 10, vertex.U, 0.001f );
			Assert.AreEqual( 1 - vertex.Position.Y / 10, vertex.V, 0.001f );
			Assert.AreEqual( vertex.Position.X, vertex.LightU, 0.001f );
			Assert.AreEqual( 0.5f, vertex.Position.Z, 0.001f );
		}
	}

	[TestMethod]
	public void BrokenWindowsKeepTheirPanelsAndTexture()
	{
		var whole = new BspSurface();
		Vector[] corners = [new( 0, 0, 0 ), new( 0, 20, 0 ), new( 0, 20, 20 ), new( 0, 0, 20 )];
		whole.Vertices.AddRange( corners.Select( corner => new BspVertex( corner, Vector.UnitX, Vector.UnitY, 1, corner.Y / 20, corner.Z / 20, 0, 0, 0 ) ) );
		whole.Indices.AddRange( [0, 1, 2, 0, 2, 3] );

		// seen against its normal, the window starts at the bottom left and its upper left panel is gone
		var pane = new GlassPane( 2, 2, 10, 10, Vector.UnitX, Vector.Zero, "1101" );
		var left = pane.Cut( whole );
		Assert.IsFalse( pane.Has( 0, 1 ) );
		Assert.IsTrue( pane.Has( -1, 1 ) );
		Assert.IsTrue( left.Vertices.All( vertex => vertex.Position.Y is >= -0.01f and <= 20.01f && vertex.Position.Z is >= -0.01f and <= 20.01f ) );
		Assert.IsTrue( left.Vertices.All( vertex => MathF.Abs( vertex.U - vertex.Position.Y / 20 ) < 0.001f && MathF.Abs( vertex.V - vertex.Position.Z / 20 ) < 0.001f ) );
		Assert.AreEqual( 0, new GlassPane( 0, 0, 0, 0, Vector.UnitX, Vector.Zero, "" ).Cut( whole ).Indices.Count );
	}

	[TestMethod]
	public void VisibilitySkipsWhatIsOutOfSight()
	{
		// 20 parts, of which the first sees the second and the last but one, past a run of zeros
		var lump = new byte[4 + 20 * 8 + 4];
		lump[0] = 20;
		lump[4] = 4 + 20 * 8;
		new byte[] { 2, 0, 1, 4 }.CopyTo( lump, 4 + 20 * 8 );
		var seen = new BspVisibility( lump ).GetSeen( 0 );
		CollectionAssert.AreEqual( new[] { 1, 18 }, Enumerable.Range( 0, 20 ).Where( i => seen[i] ).ToArray() );
		Assert.IsNull( new BspVisibility( lump ).GetSeen( -1 ) );
		Assert.IsNull( new BspVisibility( [] ).GetSeen( 0 ) );
	}

	[TestMethod]
	public void LampsFollowTheLettersOfTheirPattern()
	{
		Assert.AreEqual( 1, LightPattern.GetBrightness( "", 5 ) );
		Assert.AreEqual( 0, LightPattern.GetBrightness( "ma", LightPattern.GetLetter( 0.35 ) ) );
		Assert.AreEqual( 1, LightPattern.GetBrightness( "ma", LightPattern.GetLetter( 0.45 ) ) );
	}

	[TestMethod]
	public void ChangingLampsAreAddedToSteadyLight()
	{
		var part = new LightPart( (1, 1, 0), (2, 1, 1) );
		part.GetLayer( 4 )[1] = new Vector( 0.5f, 0, 0 );
		var read = LightPart.ReadAll( LightPart.Write( [part] ) ).Single();
		var sheet = LightPixels.Pack( Enumerable.Range( 0, 6 ).Select( i => new Vector( i ) ).ToArray() );
		read.ReadSteady( sheet, 3, 2 );

		var brightness = new float[LightPattern.STYLES];
		brightness[4] = 2;
		var mixed = read.Mix( brightness );
		Assert.AreEqual( new Vector( 4 ), LightPixels.Read( mixed, 0 ) );
		Assert.AreEqual( new Vector( 6, 5, 5 ), LightPixels.Read( mixed, 1 ) );

		read.Put( mixed, sheet, 3, 2 );
		Assert.AreEqual( new Vector( 3 ), LightPixels.Read( sheet, 3 ) );
		Assert.AreEqual( new Vector( 6, 5, 5 ), LightPixels.Read( sheet, 5 ) );
	}

	[TestMethod]
	public void GroundDetailKeepsItsPicturesAndMirrorsEverySecondOne()
	{
		var lump = new MemoryStream();
		var writer = new BinaryWriter( lump );
		writer.Write( 0 );
		writer.Write( 1 );

		foreach ( var number in new[] { -8f, 32, 8, -4, 0, 0.25f, 0.5f, 1 } )
		{
			writer.Write( number );
		}

		writer.Write( 2 );

		for ( var i = 0; i < 2; i++ )
		{
			foreach ( var number in new[] { 1f, 2, 3, 0, 90, 0 } )
			{
				writer.Write( number );
			}

			writer.Write( new byte[] { 0, 0, 7, 0, 200, 200, 200, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 1, 0, 0, 0 } );
			writer.Write( 1.5f );
		}

		var details = BspDetail.ReadAll( lump.ToArray() );
		Assert.AreEqual( 2, details.Count );
		Assert.AreEqual( (DetailShape.Card, DetailFacing.ViewerUpright, 1.5f), (details[0].Shape, details[0].Facing, details[0].Scale) );
		Assert.AreEqual( new System.Numerics.Vector2( 0, 0.25f ), details[0].Picture.HighPlace );
		Assert.AreEqual( new System.Numerics.Vector2( 0.5f, 0.25f ), details[1].Picture.HighPlace );
		Assert.AreEqual( new System.Numerics.Vector2( 0, 1 ), details[1].Picture.LowPlace );

		var broken = lump.ToArray();
		broken[4 + 4 + 32 + 4 + 24] = 9;
		Assert.ThrowsException<InvalidDataException>( () => BspDetail.ReadAll( broken ) );
	}
}
