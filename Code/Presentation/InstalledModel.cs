using System;
using Vector = System.Numerics.Vector3;

// says of a model of an installed gmod what is known of the ones servers send
public static class InstalledModel
{
	private const float BURST = 100;
	private const float PIECE_SECONDS = 10;
	private const float FLAT = 0.05f;
	private const float SHORTEST_TANGENT = 0.25f;
	private const int MAX_CORNERS = 64;

	// returns the model with its parts, bones and solids, which has no animations
	public static ContentModel Describe( string path, Model model, ContentMaterials materials )
	{
		var bones = model.Bones.AllBones;

		// what nothing bumps into has no solids
		var parts = model.Physics?.Parts ?? [];
		var solids = parts.Select( part => new MdlSolid( model.Bones.GetBone( part.BoneName )?.Index ?? 0, part.Mass, "" ) ).ToList();
		var details = new MdlDetails
		{
			Parents = bones.Select( bone => bone.Parent?.Index ?? -1 ).ToList(),
			Lengths = bones.Select( bone => bone.Parent is { } parent ? bone.LocalTransform.Position.Distance( parent.LocalTransform.Position ) : 0 ).ToList(),
			Solids = solids,
			Pieces = StandInProps.GetPieces( path ).Select( piece => new MdlPiece( piece, BURST, PIECE_SECONDS ) ).ToList()
		};
		var groups = model.Parts.All.Select( part => (part.Name, part.Choices.Count) ).ToList();
		var hulls = solids.Count == 1 ? parts[0].Hulls.Select( MakeHull ).ToList() : [];

		foreach ( var material in model.Materials )
		{
			SourceSurface.LightByPlace( material );
		}

		return new ContentModel( model, new Dictionary<int, SequenceInfo>(), groups, hulls, details, Enumerable.Range( 0, model.Materials.Length ).ToList(), [] ) { Repairs = Repair( model, materials ) };
	}

	// returns surfaces of our own for a model that does not say which way its textures run, which the engine's would shine endlessly on
	private static List<IReadOnlyDictionary<int, Material>> Repair( Model model, ContentMaterials materials )
	{
		if ( !Array.Exists( model.GetVertices(), vertex => !(vertex.Tangent.LengthSquared > SHORTEST_TANGENT) ) )
			return [];

		var skins = Math.Max( 1, model.MaterialGroupCount );
		return Enumerable.Range( 0, skins ).Select( skin => FindOurs( skin == 0 ? model.Materials : model.GetMaterials( skin ), materials ) ).ToList();
	}

	// returns our own version of each of a list of materials, by its place
	private static IReadOnlyDictionary<int, Material> FindOurs( IEnumerable<Material> originals, ContentMaterials materials )
	{
		return originals.Select( ( original, place ) => (place, Ours: materials.Find( InstalledGmod.GetMaterialName( original ) )) )
			.Where( pair => pair.Ours is not null )
			.ToDictionary( pair => pair.place, pair => pair.Ours );
	}

	// returns a solid part with a triangle for each of its sides
	private static PhyHull MakeHull( PhysicsGroupDescription.BodyPart.HullPart hull )
	{
		var corners = hull.GetPoints().Select( point => (Vector)point ).Take( MAX_CORNERS ).ToList();
		var sides = new HashSet<(int, int, int, int)>();
		var triangles = new List<int>();

		for ( var a = 0; a < corners.Count; a++ )
		{
			for ( var b = a + 1; b < corners.Count; b++ )
			{
				for ( var c = b + 1; c < corners.Count; c++ )
				{
					var normal = SourceMath.Normalize( Vector.Cross( corners[b] - corners[a], corners[c] - corners[a] ) );

					if ( normal == Vector.Zero )
						continue;

					var distance = Vector.Dot( normal, corners[a] );

					// a side has everything else behind it
					if ( corners.Exists( corner => Vector.Dot( normal, corner ) > distance + FLAT ) && corners.Exists( corner => Vector.Dot( normal, corner ) < distance - FLAT ) )
						continue;

					if ( sides.Add( ((int)(normal.X * 100), (int)(normal.Y * 100), (int)(normal.Z * 100), (int)distance) ) )
						triangles.AddRange( [a, b, c] );
				}
			}
		}

		return new PhyHull( corners, triangles );
	}
}
