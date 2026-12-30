using Sandbox.UI;

[Icon( "cable" )]
[Title( "Wire" )]
[Group( "#spawnmenu.utility.group.utilities" )]
[Order( 4 )]
public sealed class WireSettingsPage : UtilityPage
{
	readonly WireSettings _settings = new();

	public WireSettingsPage()
	{
		AddClass( "page" );

		var sheet = AddChild<UISheet>();
		sheet.Target = _settings;
		sheet.PropertyFilter = UISheet.PropertiesAndButtons;
	}

	sealed class WireSettings
	{
		/// <summary>
		/// Shows debug overlay text when looking at a wired entity.
		/// </summary>
		[Property, Title( "Show Wire Overlay" ), Order( 0 )]
		[Description( "Shows debug overlay text when looking at a wired entity." )]
		public bool ShowOverlay
		{
			get => WireOverlaySystem.GetShowOverlay();
			set => WireOverlaySystem.SetShowOverlay( value );
		}
	}
}
