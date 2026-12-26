using System;
using System.Threading.Tasks;

// turns source engine models into s&box ones in the background
public sealed class ContentModels
{
	private const float MAX_COMBINED_VALUES = 3000000;
	private const float SAME_PLACE = 0.01f;

	// how long models of an installed gmod may hold up one frame
	private const double INSTALLED_SECONDS = 0.004;

	// everything read from a model's files, ready to hand to the engine
	private sealed record Parts( MdlFile File, List<MdlMesh> Meshes, PhyFile Collision, List<(MdlSequence Sequence, List<Transform[]> Frames)> Animations, MdlDetails Details );

	private readonly ContentFiles files;
	private readonly ContentMaterials materials;
	private readonly HashSet<string> loading = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, ContentModel> models = new( StringComparer.OrdinalIgnoreCase );
	private readonly Queue<string> installed = new();

	// the ends of the names of the files a model is in
	private static readonly string[] FILES = [".mdl", ".vvd", ".dx90.vtx", ".phy", ".ani"];

	public ContentModels( ContentFiles files, ContentMaterials materials )
	{
		this.files = files;
		this.materials = materials;
		files.OnAdded += ForgetMissing;
	}

	// looks again for models whose files were not here
	private void ForgetMissing()
	{
		foreach ( var path in models.Where( pair => pair.Value is null && !loading.Contains( pair.Key ) ).Select( pair => pair.Key ).ToList() )
		{
			models.Remove( path );
		}
	}

	// returns a model by its path, or null while it is being read or if its files are not here
	public ContentModel Find( string path )
	{
		if ( models.TryGetValue( path, out var model ) )
			return model;

		models[path] = null;

		if ( files.Contains( path ) )
			_ = Load( path, () => Task.FromResult( files ) );
		else if ( InstalledPackages.Has( path ) )
			_ = Load( path, () => Unpack( path ) );
		else if ( InstalledGmod.HasModel( path ) )
			LoadInstalled( path );

		return null;
	}

	// returns true if a model by its path is here or will be
	public bool Has( string path )
	{
		return files.Contains( path ) || InstalledPackages.Has( path ) || InstalledGmod.HasModel( path );
	}

	private void LoadInstalled( string path )
	{
		loading.Add( path );
		installed.Enqueue( path );

		if ( installed.Count == 1 )
			_ = LoadInstalled();
	}

	// takes in the wanted models of an installed gmod, a few in each frame
	private async Task LoadInstalled()
	{
		await GameTask.Yield();
		var start = RealTime.NowDouble;

		while ( installed.TryPeek( out var path ) )
		{
			try
			{
				models[path] = InstalledGmod.LoadModel( path ) is { } model ? InstalledModel.Describe( path, model, materials ) : null;
			}
			catch ( Exception error )
			{
				Log.Warning( $"could not use {path}: {error.Message}" );
			}

			loading.Remove( path );
			installed.Dequeue();

			if ( RealTime.NowDouble - start < INSTALLED_SECONDS )
				continue;

			await GameTask.Delay( 1 );
			start = RealTime.NowDouble;
		}
	}

	// returns true while a model is being read
	public bool IsLoading( string path )
	{
		return loading.Contains( path );
	}

	// reads a model away from the main thread, then builds it
	private async Task Load( string path, Func<Task<ContentFiles>> open )
	{
		loading.Add( path );

		try
		{
			var from = await open();
			var parts = await GameTask.RunInThreadAsync( () => Read( path, from ) );
			models[path] = Build( path, parts );
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not read {path}: {error.Message}" );
		}

		loading.Remove( path );
	}

	// takes the files of a model out of the packages of an installed gmod
	private async Task<ContentFiles> Unpack( string path )
	{
		var found = new MemoryFiles();

		foreach ( var name in FILES.Select( end => ContentPath.Clean( path[..^".mdl".Length] + end ) ) )
		{
			if ( await InstalledPackages.Read( name ) is { } contents )
				found.Add( name, contents );
		}

		var unpacked = new ContentFiles();
		unpacked.Add( found );
		await UnpackMaterials( new MdlFile( unpacked.Read( path ) ) );
		return unpacked;
	}

	// keeps what the materials of a model say of themselves, which the engine's versions of them leave out
	private async Task UnpackMaterials( MdlFile file )
	{
		foreach ( var texture in file.Textures )
		{
			var name = file.TextureFolders.Append( "" ).Select( folder => ContentPath.Clean( $"materials/{folder}/{texture}.vmt".Replace( "//", "/" ) ) ).FirstOrDefault( name => files.Contains( name ) || InstalledPackages.Has( name ) );

			if ( name is not null && !files.Contains( name ) )
				materials.Scripts.Add( name, await InstalledPackages.Read( name ) );
		}
	}

	private Parts Read( string path, ContentFiles from )
	{
		var start = path[..^".mdl".Length];
		var file = new MdlFile( from.Read( path ) );
		var meshes = file.ReadMeshes( path, from );
		var collision = from.Read( $"{start}.phy" ) is { } shapes ? new PhyFile( shapes ) : null;
		var details = MdlDetails.Read( file, collision, name => files.Contains( $"materials/{name}.vmt" ) || InstalledPackages.Has( $"materials/{name}.vmt" ) );
		return new Parts( file, meshes, collision, ReadAnimations( file, from.Read( $"{start}.ani" ) ), details );
	}

	// returns every animation's poses, or none if the model never leaves the pose it was made in
	private static List<(MdlSequence, List<Transform[]>)> ReadAnimations( MdlFile file, byte[] outside )
	{
		var animations = new List<(MdlSequence, List<Transform[]>)>();
		var values = 0f;

		foreach ( var sequence in MdlSequence.ReadAll( file, outside ) )
		{
			values += sequence.FrameCount * file.Bones.Count;

			if ( values > MAX_COMBINED_VALUES )
			{
				Log.Info( $"left out animations after {sequence.Name}, the model has too many" );
				break;
			}

			var poses = Enumerable.Range( 0, sequence.FrameCount ).Select( sequence.GetPose ).ToList();

			if ( !poses.Contains( null ) )
				animations.Add( (sequence, poses.Select( pose => pose.Select( bone => new Transform( bone.Position, bone.Rotation ) ).ToArray() ).ToList()) );
		}

		return animations.All( animation => animation.Item2.All( pose => IsRest( file, pose ) ) ) ? new() : animations;
	}

	private static bool IsRest( MdlFile file, Transform[] pose )
	{
		return pose.Zip( file.Bones ).All( pair => pair.First.Position.Distance( pair.Second.Position ) < SAME_PLACE && pair.First.Rotation.Distance( pair.Second.Rotation ) < 1 );
	}

	private ContentModel Build( string path, Parts parts )
	{
		var (file, meshes, collision, animations, details) = parts;

		if ( meshes.Count == 0 )
			return null;

		var builder = Model.Builder.WithName( path );
		var is_moving = animations.Count > 0 || file.Bones.Count > 1;

		foreach ( var mesh in meshes )
		{
			builder.AddMesh( MakeMesh( file, mesh ), file.BodyGroups[mesh.BodyGroup], mesh.Choice );
		}

		foreach ( var skin in file.Skins.Skip( 1 ) )
		{
			var group = builder.AddMaterialGroup( $"skin{file.Skins.ToList().IndexOf( skin )}" );

			foreach ( var mesh in meshes )
			{
				group.AddMaterial( FindMaterial( file, skin, mesh.Material ) );
			}
		}

		if ( is_moving )
			AddSkeleton( builder, file, meshes, animations );

		if ( is_moving && collision is { Solids.Count: > 1 } )
			ModelBodies.Add( builder, file, collision, details );

		var hulls = collision is { Solids.Count: 1 } ? collision.Solids[0].Hulls : new List<PhyHull>();

		foreach ( var hull in hulls )
		{
			builder.AddCollisionHull( hull.Corners.Select( corner => (Vector3)corner ).ToList() );
		}

		var sequences = animations.ToDictionary( animation => animation.Sequence.Index, animation => Describe( animation.Sequence ) );
		var groups = file.BodyGroups.Select( ( name, i ) => (name, meshes.Where( mesh => mesh.BodyGroup == i ).Select( mesh => mesh.Choice + 1 ).DefaultIfEmpty( 1 ).Max()) ).ToList();
		var model = builder.Create();
		var textures = model.Materials.Select( material => FindTexture( file, meshes.Find( mesh => FindMaterial( file, file.Skins.FirstOrDefault(), mesh.Material ) == material )?.Material ?? 0 ) ).ToList();
		return new ContentModel( model, sequences, groups, hulls, details, textures, details.Materials.Where( materials.IsColoured ).ToList() );
	}

	private static SequenceInfo Describe( MdlSequence sequence )
	{
		return new SequenceInfo( sequence.Name, sequence.Activity, sequence.Weight, (sequence.FrameCount - 1) / sequence.FrameRate, sequence.IsLooping, sequence.Events );
	}

	private Mesh MakeMesh( MdlFile file, MdlMesh source )
	{
		var vertices = source.Vertices.Select( vertex => new SkinVertex( vertex ) ).ToList();
		var mesh = new Mesh( FindMaterial( file, file.Skins.FirstOrDefault(), source.Material ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( source.Indices.Count, source.Indices );
		mesh.Bounds = BBox.FromPoints( vertices.Select( vertex => vertex.position ) );
		return mesh;
	}

	// adds the bones where the vertices expect them, and what they can do
	private static void AddSkeleton( ModelBuilder builder, MdlFile file, List<MdlMesh> meshes, List<(MdlSequence Sequence, List<Transform[]> Frames)> animations )
	{
		var rests = new List<Transform>();

		foreach ( var bone in file.Bones )
		{
			var rest = new Transform( bone.Position, bone.Rotation );
			rests.Add( bone.Parent < 0 ? rest : rests[bone.Parent].ToWorld( rest ) );
		}

		var boxes = MeasureBones( meshes, rests );

		for ( var i = 0; i < rests.Count; i++ )
		{
			var bone = file.Bones[i];
			builder.AddBone( bone.Name, rests[i].Position, rests[i].Rotation, boxes[i], bone.Parent < 0 ? null : file.Bones[bone.Parent].Name );
		}

		foreach ( var attachment in file.Attachments )
		{
			var bone = attachment.Bone >= 0 && attachment.Bone < file.Bones.Count ? file.Bones[attachment.Bone].Name : null;
			builder.AddAttachment( attachment.Name, attachment.Place.Translation, System.Numerics.Quaternion.CreateFromRotationMatrix( attachment.Place ), bone );
		}

		foreach ( var (sequence, frames) in animations )
		{
			var animation = builder.AddAnimation( sequence.Name, sequence.FrameRate ).WithLooping( sequence.IsLooping ).WithDelta( sequence.IsDelta );

			foreach ( var frame in frames )
			{
				animation.AddFrame( frame );
			}
		}
	}

	// returns the box around what each bone moves, as the bone sees it
	private static BBox[] MeasureBones( List<MdlMesh> meshes, List<Transform> rests )
	{
		var boxes = new BBox?[rests.Count];

		void Include( int bone, float weight, Vector3 position )
		{
			if ( weight <= 0 || bone >= rests.Count )
				return;

			var place = rests[bone].PointToLocal( position );
			boxes[bone] = boxes[bone]?.AddPoint( place ) ?? new BBox( place, place );
		}

		foreach ( var vertex in meshes.SelectMany( mesh => mesh.Vertices ) )
		{
			Include( vertex.Bone0, 1, vertex.Position );
			Include( vertex.Bone1, vertex.Weights.Y, vertex.Position );
			Include( vertex.Bone2, vertex.Weights.Z, vertex.Position );
		}

		return boxes.Select( box => box ?? default ).ToArray();
	}

	// returns the number of the texture a mesh's material has in the first skin
	private static int FindTexture( MdlFile file, int material )
	{
		return file.Skins.FirstOrDefault() is { } skin && material >= 0 && material < skin.Length ? skin[material] : material;
	}

	// returns the material a mesh uses in a skin, or a plain one
	private Material FindMaterial( MdlFile file, int[] skin, int index )
	{
		var texture = skin is not null && index >= 0 && index < skin.Length ? skin[index] : index;

		if ( texture >= 0 && texture < file.Textures.Count )
		{
			foreach ( var folder in file.TextureFolders.Append( "" ) )
			{
				if ( materials.Find( $"{folder}/{file.Textures[texture]}".TrimStart( '/' ) ) is { } material )
					return material;
			}
		}

		return StandInMaterials.For( texture >= 0 && texture < file.Textures.Count ? $"{file.TextureFolders.FirstOrDefault()}/{file.Textures[texture]}" : "" );
	}
}
