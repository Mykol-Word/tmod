using Sandbox.UI;

namespace Sandbox;

public static class Hud
{
	const float MarginPercent = 2f;

	public static float Scale => Screen.Height / 1080.0f;

	/// <summary>
	/// Gap between the screen edges and the HUD in screen pixels
	/// </summary>
	public static float Margin => Screen.Width * MarginPercent / 100f;

	/// <summary>
	/// <see cref="Margin"/> for panel styles, which scale it to the panel themselves
	/// </summary>
	public static Length? MarginLength => Length.ViewWidth( MarginPercent );

	private static ulong _cachedFrame;
	private static HudElement _hidden;
	private static HudElement _collecting;

	/// <summary>
	/// True if none of the given elements are hidden. HUD panels call this before drawing. The answer
	/// comes from every <see cref="IHudEvents"/> listener in the scene, asked once per frame.
	/// </summary>
	public static bool IsVisible( HudElement elements ) => (Hidden & elements) == 0;

	private static HudElement Hidden
	{
		get
		{
			if ( _cachedFrame == Application.FrameCount )
				return _hidden;

			_cachedFrame = Application.FrameCount;

			_hidden = HudElement.None;

			var scene = Game.ActiveScene;
			if ( !scene.IsValid() )
				return _hidden;

			_collecting = _hidden;
			scene.RunEvent<IHudEvents>( static x => x.OnHudVisibility( ref _collecting ) );
			_hidden = _collecting;

			return _hidden;
		}
	}
}
