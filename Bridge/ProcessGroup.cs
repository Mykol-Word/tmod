using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TerrysMod;

// programs that windows closes together with the bridge, however it ends
public static class ProcessGroup
{
	private const int EXTENDED_LIMITS = 9;
	private const uint KILL_ON_CLOSE = 0x2000;

	private static readonly IntPtr job = Create();

	// ties a program to the bridge
	public static void Add( Process process )
	{
		if ( !AssignProcessToJobObject( job, process.Handle ) )
			throw new InvalidOperationException( $"windows would not tie {process.ProcessName} to the bridge" );
	}

	private static IntPtr Create()
	{
		var created = CreateJobObjectW( IntPtr.Zero, null );
		var limits = new ExtendedLimits { Flags = KILL_ON_CLOSE };

		if ( !SetInformationJobObject( created, EXTENDED_LIMITS, ref limits, Marshal.SizeOf<ExtendedLimits>() ) )
			throw new InvalidOperationException( "windows would not make a group for programs" );

		return created;
	}

	// JOBOBJECT_EXTENDED_LIMIT_INFORMATION with only the part that is used named
	[StructLayout( LayoutKind.Explicit, Size = 144 )]
	private struct ExtendedLimits
	{
		[FieldOffset( 16 )]
		public uint Flags;
	}

	[DllImport( "kernel32", CharSet = CharSet.Unicode, SetLastError = true )]
	private static extern IntPtr CreateJobObjectW( IntPtr security, string name );

	[DllImport( "kernel32", SetLastError = true )]
	private static extern bool SetInformationJobObject( IntPtr job, int kind, ref ExtendedLimits limits, int size );

	[DllImport( "kernel32", SetLastError = true )]
	private static extern bool AssignProcessToJobObject( IntPtr job, IntPtr process );
}
