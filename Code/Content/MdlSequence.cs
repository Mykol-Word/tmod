using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

public readonly record struct MdlPose( Vector Position, Quaternion Rotation );

// one animation of a model, by the name lua and servers use
public sealed class MdlSequence
{
	private const int SEQUENCE_SIZE = 212;
	private const int ANIMATION_SIZE = 100;
	private const int BLOCK_SIZE = 8;
	private const int SECTION_SIZE = 8;
	private const int LOOPING = 1;
	private const int DELTA = 4;
	private const int MAX_FRAMES = 4096;
	private const int MAX_BLENDS = 64;

	private const int RAW_POSITION = 0x1;
	private const int RAW_ROTATION = 0x2;
	private const int ANIMATED_POSITION = 0x4;
	private const int ANIMATED_ROTATION = 0x8;
	private const int DELTA_BONE = 0x10;
	private const int RAW_ROTATION_LARGE = 0x20;

	private readonly MdlFile model;
	private readonly byte[] outside;
	private readonly int animation;

	// the number entities refer to it by
	public int Index { get; }
	public string Name { get; }
	public string Activity { get; }
	public int Weight { get; }
	public bool IsLooping { get; }

	// true if the poses are changes to put on top of another animation
	public bool IsDelta { get; }
	public float FrameRate { get; }
	public int FrameCount { get; }

	// what happens at points in it
	public IReadOnlyList<MdlEvent> Events { get; }

	private ByteView File => model.File;

	private MdlSequence( MdlFile model, byte[] outside, int index )
	{
		var at = model.File.Int( 192 ) + index * SEQUENCE_SIZE;
		Index = index;
		this.model = model;
		this.outside = outside;
		Name = File.Text( at + File.Int( at + 4 ) );
		Activity = File.Text( at + File.Int( at + 8 ) );
		Weight = File.Int( at + 20 );
		IsLooping = (File.Int( at + 12 ) & LOOPING) != 0;
		Events = MdlEvent.ReadAll( File, at );
		IsDelta = (File.Int( at + 12 ) & DELTA) != 0;

		// a sequence can mix a grid of animations, and the middle one is the plainest
		var across = Math.Clamp( File.Int( at + 68 ), 1, MAX_BLENDS );
		var down = Math.Clamp( File.Int( at + 72 ), 1, MAX_BLENDS );
		var choice = File.UShort( at + File.Int( at + 60 ) + (down / 2 * across + across / 2) * 2 );

		if ( choice >= File.Count( 180, ANIMATION_SIZE ) )
		{
			animation = -1;
			return;
		}

		animation = File.Int( 184 ) + choice * ANIMATION_SIZE;
		FrameRate = Math.Clamp( File.Float( animation + 8 ), 1, 240 );
		FrameCount = Math.Clamp( File.Int( animation + 16 ), 1, MAX_FRAMES );
	}

	// returns every animation in a model, where outside holds those kept in its .ani file or is null
	public static List<MdlSequence> ReadAll( MdlFile model, byte[] outside )
	{
		var sequences = new List<MdlSequence>();

		for ( var i = 0; i < model.File.Count( 188, SEQUENCE_SIZE ); i++ )
		{
			var sequence = new MdlSequence( model, outside, i );

			// a few shipped models name animations they do not have
			if ( sequence.animation >= 0 )
				sequences.Add( sequence );
		}

		return sequences;
	}

	// returns each bone's place relative to its parent, or null if the animation's file is missing
	public MdlPose[] GetPose( int frame )
	{
		if ( !FindFrame( ref frame, out var file, out var at ) )
			return null;

		var pose = model.Bones.Select( bone => IsDelta ? new MdlPose( Vector.Zero, Quaternion.Identity ) : new MdlPose( bone.Position, bone.Rotation ) ).ToArray();

		// each entry says how far away the next is, and bones only go up
		for ( var last = -1; file.Byte( at ) > last && file.Byte( at ) < pose.Length; )
		{
			last = file.Byte( at );
			pose[last] = ReadBone( file, at, model.Bones[last], pose[last], frame );
			var next = file.Short( at + 2 );

			if ( next == 0 )
				break;

			at += next;
		}

		return pose;
	}

	// finds the data that holds a frame, and which frame it is within that
	private bool FindFrame( ref int frame, out ByteView file, out int at )
	{
		var block = File.Int( animation + 52 );
		var offset = File.Int( animation + 56 );
		var section_frames = File.Int( animation + 84 );

		if ( section_frames > 0 )
		{
			var section = frame / section_frames;

			// the last frame has a section of its own
			if ( FrameCount > section_frames && frame == FrameCount - 1 )
				section = FrameCount / section_frames + 1;

			frame = Math.Max( 0, frame - section * section_frames );
			var entry = animation + File.Int( animation + 80 ) + section * SECTION_SIZE;
			block = File.Int( entry );
			offset = File.Int( entry + 4 );
		}

		file = File;
		at = animation + offset;

		if ( block == 0 )
			return true;

		if ( outside is null || block < 0 || block >= File.Int( 352 ) )
			return false;

		file = new ByteView( outside );
		at = File.Int( File.Int( 356 ) + block * BLOCK_SIZE ) + offset;
		return true;
	}

	private static MdlPose ReadBone( ByteView file, int at, MdlBone bone, MdlPose rest, int frame )
	{
		var flags = file.Byte( at + 1 );
		var is_delta = (flags & DELTA_BONE) != 0;
		var data = at + 4;
		var rotation = rest.Rotation;
		var position = rest.Position;

		if ( (flags & RAW_ROTATION) != 0 )
		{
			rotation = ReadRotation( file, data );
			data += 6;
		}

		if ( (flags & RAW_ROTATION_LARGE) != 0 )
		{
			rotation = ReadLargeRotation( file, data );
			data += 8;
		}

		if ( (flags & RAW_POSITION) != 0 )
			position = new Vector( file.Half( data ), file.Half( data + 2 ), file.Half( data + 4 ) );

		if ( (flags & ANIMATED_ROTATION) != 0 )
		{
			var angles = ReadValues( file, data, frame ) * bone.AngleScale;
			rotation = FromAngles( is_delta ? angles : angles + bone.Angles );
			data += 6;
		}

		if ( (flags & ANIMATED_POSITION) != 0 )
		{
			var moved = ReadValues( file, data, frame ) * bone.PositionScale;
			position = is_delta ? moved : moved + bone.Position;
		}

		return new MdlPose( position, rotation );
	}

	// returns three animated numbers, each with a list of its own
	private static Vector ReadValues( ByteView file, int at, int frame )
	{
		return new Vector( ReadValue( file, at, 0, frame ), ReadValue( file, at, 1, frame ), ReadValue( file, at, 2, frame ) );
	}

	// returns a number from a list of runs, where each holds some values and then repeats the last
	private static float ReadValue( ByteView file, int at, int axis, int frame )
	{
		var offset = file.Short( at + axis * 2 );

		if ( offset == 0 )
			return 0;

		var run = at + offset;

		while ( true )
		{
			var valid = file.Byte( run );
			var total = file.Byte( run + 1 );

			if ( total == 0 )
				return 0;

			if ( frame < total )
				return file.Short( run + (Math.Min( frame + 1, (int)valid )) * 2 );

			frame -= total;
			run += (valid + 1) * 2;
		}
	}

	// returns a rotation packed in 48 bits
	private static Quaternion ReadRotation( ByteView file, int at )
	{
		var x = (file.UShort( at ) - 32768) / 32768f;
		var y = (file.UShort( at + 2 ) - 32768) / 32768f;
		var last = file.UShort( at + 4 );
		return Complete( x, y, ((last & 0x7fff) - 16384) / 16384f, last >> 15 != 0 );
	}

	// returns a rotation packed in 64 bits
	private static Quaternion ReadLargeRotation( ByteView file, int at )
	{
		var bits = file.Long( at );
		return Complete( ReadPart( bits ), ReadPart( bits >> 21 ), ReadPart( bits >> 42 ), bits >> 63 != 0 );
	}

	private static float ReadPart( ulong bits )
	{
		return ((int)(bits & 0x1fffff) - 1048576) / 1048576.5f;
	}

	// returns a rotation whose last part was left out, as its length is known
	private static Quaternion Complete( float x, float y, float z, bool is_negative )
	{
		var w = MathF.Sqrt( MathF.Max( 0, 1 - x * x - y * y - z * z ) );
		return new Quaternion( x, y, z, is_negative ? -w : w );
	}

	// returns the rotation of roll, pitch and yaw in radians
	private static Quaternion FromAngles( Vector angles )
	{
		var (sr, cr) = MathF.SinCos( angles.X / 2 );
		var (sp, cp) = MathF.SinCos( angles.Y / 2 );
		var (sy, cy) = MathF.SinCos( angles.Z / 2 );
		return new Quaternion( sr * cp * cy - cr * sp * sy, cr * sp * cy + sr * cp * sy, cr * cp * sy - sr * sp * cy, cr * cp * cy + sr * sp * sy );
	}
}
