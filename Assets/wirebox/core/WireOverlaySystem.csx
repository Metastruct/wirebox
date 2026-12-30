/// <summary>
/// Draws debug overlay text when the local player looks at a wired entity.
/// Replaces the legacy Razor WireOverlayHud without needing SandboxPlus.GameInit.
/// </summary>
public sealed class WireOverlaySystem : GameObjectSystem
{
	public const string SettingsFile = "wirebox_settings.json";

	public bool ShowOverlay { get; set; } = true;

	public WireOverlaySystem( Scene scene ) : base( scene )
	{
		ShowOverlay = LoadShowOverlay();
		Listen( GameObjectSystem.Stage.UpdateBones, 10, OnUpdateOverlay, "WireOverlay" );
	}

	public static bool GetShowOverlay()
	{
		var sys = Game.ActiveScene?.GetSystem<WireOverlaySystem>();
		return sys is not null ? sys.ShowOverlay : LoadShowOverlay();
	}

	public static void SetShowOverlay( bool value )
	{
		var sys = Game.ActiveScene?.GetSystem<WireOverlaySystem>();
		if ( sys is not null )
			sys.ShowOverlay = value;

		SaveShowOverlay( value );
	}

	static bool LoadShowOverlay()
	{
		try
		{
			if ( !FileSystem.Data.FileExists( SettingsFile ) )
				return true;

			var text = FileSystem.Data.ReadAllText( SettingsFile );
			if ( string.IsNullOrWhiteSpace( text ) )
				return true;

			return !text.Contains( "\"ShowOverlay\":false", StringComparison.OrdinalIgnoreCase )
				&& !text.Contains( "\"ShowOverlay\": false", StringComparison.OrdinalIgnoreCase );
		}
		catch
		{
			return true;
		}
	}

	static void SaveShowOverlay( bool value )
	{
		try
		{
			FileSystem.Data.WriteAllText( SettingsFile, value ? "{\"ShowOverlay\":true}" : "{\"ShowOverlay\":false}" );
		}
		catch
		{
		}
	}

	void OnUpdateOverlay()
	{
		if ( !ShowOverlay || !Scene.IsValid() || Scene.IsEditor ) return;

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
