using System;
using System.IO;
using System.Numerics;

// gives lua the triangles of the models servers sent
public static class ModelMeshes
{
	private const int MAX_CORNERS = 300_000;
	private const int BONES = 3;

	// returns a model's meshes and how its bones rest, or nothing if its files are not here
	public static int Describe( ClientLua lua, LuaCall call )
	{
		var path = call.String( 1 ).Replace( '\\', '/' ).ToLowerInvariant();

		if ( !path.EndsWith( ".mdl" ) || lua.Files.Read( path ) is not { } contents )
		{
			lua.Api.ReportMissing( $"triangles of {path}" );
			return call.Return();
		}

		try
		{
			return Describe( lua, call, path, contents );
		}
		catch ( InvalidDataException )
		{
			return call.Return();
		}
	}

	private static int Describe( ClientLua lua, LuaCall call, string path, byte[] contents )
	{
		var file = new MdlFile( contents );
		var meshes = new LuaTable();
		var choices = ReadChoices( file, call[3] );
		var skin = file.Skins.ElementAtOrDefault( call.Integer( 4, 0 ) ) ?? file.Skins.FirstOrDefault();
		var corners = 0;

		foreach ( var mesh in file.ReadMeshes( path, lua.Files ).Where( mesh => mesh.Choice == choices[mesh.BodyGroup] ) )
		{
			corners += mesh.Indices.Count;

			if ( corners > MAX_CORNERS )
				break;

			meshes.Add( Describe( lua, file, mesh, skin ) );
		}

		return call.Return( meshes, DescribeBones( lua, file ) );
	}

	// returns which choice of each body group to give, from one number for all or a digit for each
	private static int[] ReadChoices( MdlFile file, LuaValue wanted )
	{
		var choices = new int[file.BodyGroups.Count];

		if ( wanted.String?.Text is { } digits )
		{
			for ( var i = 0; i < choices.Length && i < digits.Length; i++ )
			{
				choices[i] = char.IsAsciiDigit( digits[i] ) ? digits[i] - '0' : char.IsAsciiLetterLower( digits[i] ) ? digits[i] - 'a' + 10 : 0;
			}
		}
		else if ( wanted.TryNumber( out var body ) && body > 0 )
		{
			var rest = (int)body;

			for ( var i = 0; i < choices.Length; i++ )
			{
				var count = Math.Max( file.CountChoices( i ), 1 );
				choices[i] = rest % count;
				rest /= count;
			}
		}

		return choices;
	}

	private static LuaTable Describe( ClientLua lua, MdlFile file, MdlMesh mesh, int[] skin )
	{
		var vertices = new LuaTable();
		var triangles = new LuaTable();

		foreach ( var vertex in mesh.Vertices )
		{
			vertices.Add( Describe( lua.Api, vertex ) );
		}

		foreach ( var index in mesh.Indices )
		{
			triangles.Add( vertices[index + 1] );
		}

		var texture = skin is not null && mesh.Material >= 0 && mesh.Material < skin.Length ? skin[mesh.Material] : mesh.Material;
		var name = file.Textures.ElementAtOrDefault( texture ) ?? "";
		var material = file.TextureFolders.Select( folder => $"{folder}/{name}".TrimStart( '/' ) ).FirstOrDefault( found => lua.Files.Contains( $"materials/{found}.vmt" ) ) ?? name;
		return new LuaTable { ["material"] = material, ["triangles"] = triangles, ["verticies"] = vertices };
	}

	private static LuaTable Describe( LuaApi api, MdlVertex vertex )
	{
		var weights = new LuaTable();
		var bones = new[] { (vertex.Bone0, vertex.Weights.X), (vertex.Bone1, vertex.Weights.Y), (vertex.Bone2, vertex.Weights.Z) };

		foreach ( var (bone, weight) in bones.Take( BONES ).Where( pair => pair.Item2 > 0 ) )
		{
			weights.Add( new LuaTable { ["bone"] = bone, ["weight"] = weight } );
		}

		return new LuaTable
		{
			["pos"] = VectorApi.Make( api, vertex.Position ),
			["normal"] = VectorApi.Make( api, vertex.Normal ),
			["tangent"] = VectorApi.Make( api, vertex.Tangent ),
			["binormal"] = VectorApi.Make( api, Vector3.Cross( vertex.Normal, vertex.Tangent ) * vertex.TangentSide ),
			["userdata"] = MakeList( vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z, vertex.TangentSide ),
			["u"] = vertex.U,
			["v"] = vertex.V,
			["weights"] = weights
		};
	}

	private static LuaTable MakeList( params ReadOnlySpan<float> numbers )
	{
		var list = new LuaTable();

		foreach ( var number in numbers )
		{
			list.Add( number );
		}

		return list;
	}

	// returns where each bone rests in the model, turned around as gmod gives them, and what each hangs from
	private static LuaTable DescribeBones( ClientLua lua, MdlFile file )
	{
		var places = new Matrix4x4[file.Bones.Count];
		var bones = new LuaTable();

		for ( var i = 0; i < places.Length; i++ )
		{
			var bone = file.Bones[i];
			places[i] = Matrix4x4.CreateFromQuaternion( bone.Rotation ) * Matrix4x4.CreateTranslation( bone.Position );

			if ( bone.Parent >= 0 )
				places[i] *= places[bone.Parent];

			Matrix4x4.Invert( places[i], out var inverse );
			bones[i] = new LuaTable { ["parent"] = bone.Parent, ["matrix"] = SurfaceApi.ToMatrix( lua.Api, inverse ) };
		}

		return bones;
	}
}
