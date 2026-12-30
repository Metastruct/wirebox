/// <summary>
/// Draws debug overlay text when the local player looks at a wired entity.
/// Replaces the legacy Razor WireOverlayHud without needing SandboxPlus.GameInit.
/// </summary>
public sealed class WireOverlaySystem : GameObjectSystem
{
	public WireOverlaySystem( Scene scene ) : base( scene )
	{
		Listen( GameObjectSystem.Stage.UpdateBones, 10, OnUpdateOverlay, "WireOverlay" );
	}

	void OnUpdateOverlay()
	{
		if ( !Scene.IsValid() || Scene.IsEditor ) return;

		var cam = Scene.Camera;
		if ( !cam.IsValid() ) return;

		var player = Scene.GetAllComponents<Player>().FirstOrDefault( p => !p.IsProxy );
		var trace = Scene.Trace.Ray( cam.WorldPosition, cam.WorldPosition + cam.WorldRotation.Forward * 160f )
			.UseHitboxes()
			.WithAnyTags( "solid", "npc", "glass" )
			.WithoutTags( "debris", "player" )
			.Size( 2 );

		if ( player.IsValid() )
			trace = trace.IgnoreGameObjectHierarchy( player.GameObject );

		var tr = trace.Run();
		if ( !tr.Hit || !tr.GameObject.IsValid() ) return;

		if ( tr.GameObject.GetComponentInParent<WireNode>() is WireNode wireEntity )
		{
			var text = wireEntity.GetOverlayText();
			if ( !string.IsNullOrEmpty( text ) )
			{
				tr.GameObject.DebugOverlay.Text( tr.EndPosition, text, 12, overlay: true );
			}
		}
	}
}
