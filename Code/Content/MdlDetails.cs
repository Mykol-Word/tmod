using System;
using Vector = System.Numerics.Vector3;

// a number between two others that animations are blended by
public readonly record struct MdlRange( string Name, float Start, float End );

// a box around a bone that shots hit, with the part of the body it is
public readonly record struct MdlHitBox( int Bone, int Group, Vector Mins, Vector Maxs );

// a solid part of a model that moves by itself, which is a bone's
public readonly record struct MdlSolid( int Bone, float Mass, string Surface );

// how two solid parts hang together, with how far the second turns around each axis in degrees
public readonly record struct MdlJoint( int Parent, int Child, Vector Least, Vector Most );

// what a model breaks into, thrown as fast as it says from where the model was
public readonly record struct MdlPiece( string Model, float Burst, float Seconds );

// what can be asked about a model beyond how it looks
public sealed record MdlDetails
{
	private const float STANDARD_MASS = 1;
	private const float STANDARD_BURST = 100;
	private const float STANDARD_SECONDS = 10;

	public static readonly MdlDetails NONE = new();

	// the number of the bone each bone hangs from, or -1
	public IReadOnlyList<int> Parents { get; init; } = [];

	// how far each bone rests from the one it hangs from
	public IReadOnlyList<float> Lengths { get; init; } = [];
	public IReadOnlyList<MdlRange> PoseParameters { get; init; } = [];

	// the parts of a face that can be moved
	public IReadOnlyList<MdlRange> Flexes { get; init; } = [];
	public IReadOnlyList<IReadOnlyList<MdlHitBox>> HitBoxSets { get; init; } = [];
	public IReadOnlyList<MdlSolid> Solids { get; init; } = [];
	public IReadOnlyList<MdlJoint> Joints { get; init; } = [];

	// the solid parts that bump into each other, or null if all do that do not hang together
	public IReadOnlySet<(int, int)> Bumping { get; init; }
	public IReadOnlyList<string> Materials { get; init; } = [];
	public IReadOnlyList<MdlPiece> Pieces { get; init; } = [];

	// gathers what a model's files say, with a function that knows which materials exist
	public static MdlDetails Read( MdlFile file, PhyFile collision, Func<string, bool> has_material )
	{
		return new MdlDetails
		{
			Parents = file.Bones.Select( bone => bone.Parent ).ToList(),
			Lengths = file.Bones.Select( bone => bone.Parent < 0 ? 0 : bone.Position.Length() ).ToList(),
			PoseParameters = file.PoseParameters,
			Flexes = file.Flexes,
			HitBoxSets = file.HitBoxSets,
			Solids = ReadSolids( file, collision ),
			Joints = FindBlocks( collision, "ragdollconstraint" ).Select( ReadJoint ).ToList(),
			Pieces = FindBlocks( collision, "break" ).Select( ReadPiece ).ToList(),
			Bumping = FindBlocks( collision, "collisionrules" ).Select( ReadBumping ).FirstOrDefault(),
			Materials = file.Textures.Select( texture => file.TextureFolders.Select( folder => $"{folder}/{texture}".TrimStart( '/' ) ).FirstOrDefault( has_material ) ).Where( path => path is not null ).ToList()
		};
	}

	private static IEnumerable<KeyValues> FindBlocks( PhyFile collision, string name )
	{
		return collision?.Settings.Children.Where( entry => entry.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) ) ?? [];
	}

	private static float ReadNumber( KeyValues block, string name, float fallback = 0 )
	{
		return float.TryParse( block.Get( name ), System.Globalization.CultureInfo.InvariantCulture, out var number ) && float.IsFinite( number ) ? number : fallback;
	}

	private static MdlPiece ReadPiece( KeyValues block )
	{
		var name = block.Get( "model" ).Replace( '\\', '/' ).ToLowerInvariant();
		var path = name.EndsWith( ".mdl" ) ? name : $"{name}.mdl";
		return new MdlPiece( path.StartsWith( "models/" ) ? path : $"models/{path}", ReadNumber( block, "burst", STANDARD_BURST ), ReadNumber( block, "fadetime", STANDARD_SECONDS ) );
	}

	private static MdlJoint ReadJoint( KeyValues block )
	{
		return new MdlJoint( (int)ReadNumber( block, "parent", -1 ), (int)ReadNumber( block, "child", -1 ), ReadLimits( block, "min" ), ReadLimits( block, "max" ) );
	}

	private static Vector ReadLimits( KeyValues block, string end )
	{
		return new Vector( ReadNumber( block, $"x{end}" ), ReadNumber( block, $"y{end}" ), ReadNumber( block, $"z{end}" ) );
	}

	// returns the pairs of parts that bump into each other, the smaller number first
	private static IReadOnlySet<(int, int)> ReadBumping( KeyValues block )
	{
		var pairs = new HashSet<(int, int)>();

		foreach ( var entry in block.Children.Where( entry => entry.Name.Equals( "collisionpair", StringComparison.OrdinalIgnoreCase ) ) )
		{
			var parts = (entry.Value ?? "").Split( ',' );

			if ( parts.Length == 2 && int.TryParse( parts[0], out var first ) && int.TryParse( parts[1], out var second ) )
				pairs.Add( (Math.Min( first, second ), Math.Max( first, second )) );
		}

		return pairs;
	}

	private static List<MdlSolid> ReadSolids( MdlFile file, PhyFile collision )
	{
		var solids = new List<MdlSolid>();

		foreach ( var solid in FindBlocks( collision, "solid" ) )
		{
			// a model without moving parts names its only one after itself
			var bone = Math.Max( file.Bones.ToList().FindIndex( bone => bone.Name.Equals( solid.Get( "name" ), StringComparison.OrdinalIgnoreCase ) ), 0 );
			var mass = ReadNumber( solid, "mass", STANDARD_MASS );
			solids.Add( new MdlSolid( bone, mass, solid.Get( "surfaceprop" ) ) );
		}

		return solids;
	}
}
