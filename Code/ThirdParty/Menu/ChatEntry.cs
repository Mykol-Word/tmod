using System;
using Sandbox.UI;

namespace Sandbox;

/// <summary>
/// A text input that finishes what is typed on tab instead of moving on.
/// </summary>
public sealed class ChatEntry : TextEntry
{
	public Func<string, string> OnTab { get; set; }

	public override void OnButtonTyped( ButtonEvent e )
	{
		if ( e.Button != "tab" || OnTab is null )
		{
			base.OnButtonTyped( e );
			return;
		}

		e.StopPropagation = true;
		Text = OnTab( Text );
		CaretPosition = TextLength;
	}
}
