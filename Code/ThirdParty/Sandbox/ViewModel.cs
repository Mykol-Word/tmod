using System;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Places and animates the local player's first-person weapon model.
/// </summary>
public partial class ViewModel : Sandbox.BaseWeaponModel
{
	/// <summary>
	/// Horizontal field of view at 16:9 used to frame this weapon in first person.
	/// </summary>
	[Property, Range( 60f, 120f )]
	public float FieldOfView { get; set; } = 90f;

	private Vector3? _unscaledWorldScale;

	/// <summary>
	/// A sound to play at a specific time during reload.
	/// </summary>
	public record struct ReloadSoundEntry
	{
		/// <summary>
		/// Seconds after reload starts to play this sound.
		/// </summary>
		[KeyProperty] public float Time { get; set; }

		/// <summary>
		/// The sound to play.
		/// </summary>
		[Property, KeyProperty] public SoundEvent Sound { get; set; }
	}

	/// <summary>
	/// Timed sound events to play during reload.
	/// </summary>
	[Property, Group( "Reload Sounds" )]
	public List<ReloadSoundEntry> ReloadSoundEvents { get; set; } = new();

	/// <summary>
	/// Timed sound events to play during each incremental reload cycle.
	/// </summary>
	[Property, Group( "Reload Sounds" )]
	public List<ReloadSoundEntry> IncrementalReloadSoundEvents { get; set; } = new();

	/// <summary>
	/// Timed sound events played when starting an incremental reload sequence.
	/// </summary>
	[Property, Group( "Reload Sounds" )]
	public List<ReloadSoundEntry> IncrementalReloadStartSounds { get; set; } = new();

	/// <summary>
	/// Timed sound events played when finishing an incremental reload sequence.
	/// </summary>
	[Property, Group( "Reload Sounds" )]
	public List<ReloadSoundEntry> IncrementalReloadFinishSounds { get; set; } = new();

	private CancellationTokenSource _reloadSoundCts;
	private CancellationTokenSource _reloadFinishSoundCts;

	/// <summary>
	/// Turns on incremental reloading parameters.
	/// </summary>
	[Property, Group( "Animation" )]
	public bool IsIncremental { get; set; } = false;

	/// <summary>
	/// Shifts the weapon as the player turns.
	/// </summary>
	[Property, Group( "Inertia" )]
	public bool LookInertia { get; set; } = false;

	/// <summary>
	/// Multiplies the distance the weapon sways. A value of 1 gives normal sway.
	/// </summary>
	[Property, Group( "Inertia" ), ShowIf( nameof( LookInertia ), true )]
	public float LookInertiaAmount { get; set; } = 1.0f;

	protected override void OnStart()
	{
		foreach ( var renderer in GetComponentsInChildren<ModelRenderer>() )
		{
			// Don't render shadows for viewmodels
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		}
	}

	/// <summary>
	/// True if the weapon has nothing loaded.
	/// </summary>
	public bool IsEmpty { get; set; }

	/// <summary>
	/// Puts the weapon in front of a camera and lets its animation move the camera around it.
	/// </summary>
	public void Refresh( CameraComponent camera, ViewModelMotion motion, Vector3 velocity, bool isOnGround, bool allowFalling )
	{
		var view = camera.WorldTransform;
		var rotation = view.Rotation;
		var position = view.Position;

		if ( MovementBob )
			ApplyMovementBob( motion, velocity, isOnGround, allowFalling, view.Rotation, ref position, ref rotation );

		if ( LookInertia )
			position += motion.GetSway( view.Rotation ) * LookInertiaAmount;

		WorldPosition = position;
		WorldRotation = rotation;

		if ( Renderer.TryGetBoneTransformLocal( "camera", out var bone ) )
		{
			const float scale = 0.5f;
			camera.WorldPosition = view.Position + view.Rotation * bone.Position * scale;
			camera.WorldRotation = view.Rotation * (bone.Rotation * scale);
		}

		// Start from the original scale each frame so changing FOV never compounds.
		_unscaledWorldScale ??= WorldScale;
		var final = camera.WorldTransform;
		var model = final.ToLocal( WorldTransform ).WithScale( _unscaledWorldScale.Value );
		WorldTransform = final.WithScale( new Vector3( GetDepthScale( camera, camera.FieldOfView ), 1f, 1f ) ).ToWorld( model );
	}

	private float GetDepthScale( CameraComponent camera, float renderFov )
	{
		if ( camera.Orthographic ) return 1f;

		// Match the player camera's vertical framing across aspect ratios.
		var targetTan = MathF.Tan( FieldOfView.Clamp( 60f, 120f ).DegreeToRadian() * 0.5f ) * (9f / 16f);
		if ( camera.FovAxis == CameraComponent.Axis.Horizontal )
		{
			var viewport = camera.ScreenRect;
			if ( viewport.Width <= 0f || viewport.Height <= 0f ) return 1f;

			targetTan *= viewport.Width / viewport.Height;
		}

		return targetTan / MathF.Tan( renderFov.Clamp( 1f, 179f ).DegreeToRadian() * 0.5f );
	}

	/// <summary>
	/// Pulses a one-shot input on the viewmodel's active animation graph.
	/// </summary>
	internal void TriggerAnimation( string name )
	{
		if ( !Renderer.IsValid() ) return;

		Renderer.Animation.Parameters.TryTrigger( name );
	}

	public override void OnAttack( Vector3? hitPoint = null, Vector3? origin = null )
	{
		Renderer?.Animation.Parameters.TrySet( "b_empty", IsEmpty );
		base.OnAttack( hitPoint, origin );

		// The engine parents the flash to the muzzle, but its particles default to
		// world space. Keep first-person flashes attached through recoil and sway.
		if ( MuzzleGameObject.IsValid() )
		{
			foreach ( var effect in MuzzleGameObject.GetComponentsInChildren<ParticleEffect>( true ) )
				effect.LocalSpace = 1.0f;
		}
	}

	/// <summary>
	/// Plays the empty-trigger animation.
	/// </summary>
	public override void OnDryFire() => TriggerAnimation( "b_attack_dry" );

	/// <summary>
	/// Called when starting to reload a weapon.
	/// </summary>
	public override void OnReloadStart()
	{
		if ( Renderer?.Animation.Graph is not null )
		{
			var parameters = Renderer.Animation.Parameters;
			parameters.TrySet( "b_empty", IsEmpty );
			parameters.TryTrigger( "b_reload" );
		}

		if ( IsIncremental )
			StartSounds( IncrementalReloadStartSounds, ref _reloadFinishSoundCts );
		else
			StartSounds( ReloadSoundEvents, ref _reloadSoundCts );
	}

	/// <summary>
	/// Called when incrementally reloading a weapon.
	/// </summary>
	public override void OnIncrementalReload()
	{
		if ( Renderer?.Animation.Graph is not null )
		{
			var parameters = Renderer.Animation.Parameters;
			parameters.TryTrigger( "b_reloading_shell" );
		}

		StartSounds( IncrementalReloadSoundEvents, ref _reloadSoundCts );
	}

	/// <summary>
	/// Plays the reload finish animation and its sounds.
	/// </summary>
	public override void OnReloadFinish()
	{
		CancelSounds( ref _reloadSoundCts );

		if ( IsIncremental )
			StartSounds( IncrementalReloadFinishSounds, ref _reloadFinishSoundCts );

		Renderer?.Animation.Parameters.TryTrigger( "b_reload_finish" );
	}

	public override void OnReloadCancel()
	{
		Renderer?.Animation.Parameters.TryTrigger( "b_reload_cancel" );
		CancelSounds( ref _reloadSoundCts );
		CancelSounds( ref _reloadFinishSoundCts );
	}

	private void StartSounds( List<ReloadSoundEntry> events, ref CancellationTokenSource cts )
	{
		CancelSounds( ref cts );

		if ( events.Count == 0 )
			return;

		cts = new CancellationTokenSource();
		_ = PlaySoundsAsync( events, cts.Token );
	}

	private void CancelSounds( ref CancellationTokenSource cts )
	{
		if ( cts is null ) return;

		cts.Cancel();
		cts.Dispose();
		cts = null;
	}

	private async Task PlaySoundsAsync( List<ReloadSoundEntry> events, CancellationToken ct )
	{
		var sorted = events.OrderBy( e => e.Time ).ToList();
		var elapsed = 0f;

		foreach ( var entry in sorted )
		{
			var delay = entry.Time - elapsed;

			if ( delay > 0f )
				await Task.DelaySeconds( delay, ct );

			if ( ct.IsCancellationRequested )
				return;

			if ( entry.Sound is not null )
				GameObject.PlaySound( entry.Sound );

			elapsed = entry.Time;
		}
	}
}
