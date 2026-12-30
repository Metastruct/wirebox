[Title( "Wire Debugger" )]
[Icon( "bug_report" )]
[ClassName( "wire_debugger" )]
[Group( "Wirebox" )]
public sealed class WireDebuggerTool : ToolMode
{
	private readonly List<GameObject> watchedEntities = [];

	public override string Description => "Click wired entities to watch their live Input/Output values on screen.";
	public override string PrimaryAction => "Watch / Unwatch Entity";
	public override string ReloadAction => "Clear Watch List";
	public override string MenuAction => "Return to Wiring";

	protected override void OnStart()
	{
		base.OnStart();
		RegisterAction( ToolInput.Primary, () => PrimaryAction, OnToggleWatch );
		RegisterAction( ToolInput.Reload, () => ReloadAction, () => watchedEntities.Clear() );
	}

	public override void OnControl()
	{
		if ( Input.Pressed( "ToolMenu" ) )
		{
			Toolgun.SetToolMode( "wire_wiring" );
			return;
		}
		base.OnControl();
		DrawWatchOverlay();
	}

	void OnToggleWatch()
	{
		var point = TraceSelect();
		if ( !point.IsValid() || point.IsWorld ) return;

		var comp = point.GameObject.GetComponentInParent<WireNode>();
		if ( !comp.IsValid() ) return;

		var go = comp.GameObject;
		if ( watchedEntities.Contains( go ) )
			watchedEntities.Remove( go );
		else
			watchedEntities.Add( go );

		ShootEffects( point );
	}

	void DrawWatchOverlay()
	{
		watchedEntities.RemoveAll( x => !x.IsValid() );
		if ( watchedEntities.Count == 0 ) return;

		float x = 24f;
		float y = 140f;

		foreach ( var go in watchedEntities )
		{
			var wireComp = go.GetComponent<WireNode>();
			var title = wireComp.IsValid() ? wireComp.GetOverlayText() : "";
			if ( string.IsNullOrWhiteSpace( title ) ) title = go.Name;

			DebugOverlay.ScreenText( new Vector2( x, y ), title, 14, color: Color.Orange );
			y += 18f;

			if ( wireComp.IsValid() )
			{
				foreach ( var line in wireComp.GetInputNames( true ) )
				{
					DebugOverlay.ScreenText( new Vector2( x + 8f, y ), $"IN  {line}", 13, color: Color.Cyan );
					y += 16f;
				}

				foreach ( var line in wireComp.GetOutputNames( true ) )
				{
					DebugOverlay.ScreenText( new Vector2( x + 8f, y ), $"OUT {line}", 13, color: Color.Green );
					y += 16f;
				}
			}

			y += 10f;
		}
	}
}
