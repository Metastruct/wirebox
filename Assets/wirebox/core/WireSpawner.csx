using Sandbox.UI;

/// <summary>
/// Shared helper for spawning wired props/entities from sealed ToolMode scripts.
/// </summary>
public sealed class WireSpawner
{
	public int Turns;

	public void Rotate() => Turns = (Turns + 1) % 4;

	public static Model ResolveModel( string path, string fallback )
	{
		if ( !string.IsNullOrWhiteSpace( path ) && path.EndsWith( ".vmdl", StringComparison.OrdinalIgnoreCase )
			&& FileSystem.Mounted.FileExists( path + "_c" ) )
		{
			var model = Model.Load( path );
			if ( model is not null && !model.IsError && model.Physics is not null && model.Physics.Parts.Count > 0 )
				return model;
		}
		return Model.Load( fallback );
	}

	// SelectionPoint.Forward is the hit normal. Wirebox models sit on local -Z.
	// Use the target's axes on flat faces so a snapped part stays square to its prop.
	public static Transform Placement( Model model, ToolMode.SelectionPoint point, int turns )
	{
		var surface = point.WorldTransform();
		var normal = surface.Rotation.Forward;
		var axes = point.GameObject.WorldRotation;
		var forward = Vector3.Down;
		if ( MathF.Abs( normal.z ) > 0.7f )
		{
			forward = axes.Forward;
			if ( MathF.Abs( forward.Dot( normal ) ) > 0.95f ) forward = axes.Up;
		}
		forward = (forward - normal * forward.Dot( normal )).Normal;
		var rotation = Rotation.LookAt( forward, normal ) * Rotation.FromYaw( (turns % 4) * 90f );
		var bounds = model.PhysicsBounds;
		var foot = new Vector3( bounds.Center.x, bounds.Center.y, MathF.Min( bounds.Mins.z, model.Bounds.Mins.z ) );
		return new Transform( surface.Position + normal * 0.05f - rotation * foot, rotation );
	}

	public static GameObject CreateProp( string title, string modelPath, string fallbackModel, int turns, ToolMode.SelectionPoint point, bool noWeld )
	{
		var model = ResolveModel( modelPath, fallbackModel );
		var transform = Placement( model, point, turns );

		var go = new GameObject( false, title );
		go.Tags.Add( "removable" );
		go.Tags.Add( "solid" );
		go.WorldTransform = transform;

		var prop = go.AddComponent<Prop>();
		prop.Model = model;

		if ( !noWeld && point.GameObject.IsValid() )
		{
			var joint = go.AddComponent<FixedJoint>();
			joint.Attachment = Joint.AttachmentMode.LocalFrames;
			joint.LocalFrame2 = point.GetWeldFrame( transform );
			joint.LocalFrame1 = new Transform();
			joint.AngularFrequency = 0;
			joint.LinearFrequency = 0;
			joint.Body = point.GameObject;
			joint.EnableCollision = false;
		}

		return go;
	}

	public void Preview( string modelPath, string fallbackModel, ToolMode.SelectionPoint point )
	{
		if ( Input.Pressed( "reload" ) ) Rotate();
		if ( !point.IsValid() ) return;
		var model = ResolveModel( modelPath, fallbackModel );
		var transform = Placement( model, point, Turns );
		point.GameObject.DebugOverlay.Model( model, Color.White.WithAlpha( 0.65f ), transform: transform );
	}

	public static Dictionary<string, string> Models()
	{
		return new Dictionary<string, string>
		{
			["katlatze/chip_rectangle"] = "Chip",
			["katlatze/chip_square"] = "Square",
			["katlatze/chip_rectangle_logo"] = "Logo",
			["fasteroid/gate2x1"] = "2×1",
			["fasteroid/gate2x2"] = "2×2",
			["fasteroid/gate4x1"] = "4×1",
			["fasteroid/gate4x2"] = "4×2",
			["katlatze/button"] = "Button",
			["katlatze/constant_value"] = "Value",
			["katlatze/e2"] = "E2",
			["katlatze/gyroscope"] = "Gyro",
			["katlatze/apc"] = "APC",
			["katlatze/lightbridge"] = "Bridge"
		};
	}

	/// <summary>
	/// Per-tool model categories modeled after GMod Wiremod's ModelPlug lists.
	/// Optional parent-game models (e.g. from sqbox or sandbox) are included only when mounted.
	/// </summary>
	public static Dictionary<string, string> ModelsForCategory( string category )
	{
		var raw = category switch
		{
			"button" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/button.vmdl"] = "Button",
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/props_citizen_tech/firetrap_buttonpad.vmdl"] = "Button Pad",
			},
			"gate" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/katlatze/chip_rectangle_logo.vmdl"] = "Logo",
				["models/wirebox/katlatze/constant_value.vmdl"] = "Value",
				["models/wirebox/katlatze/e2.vmdl"] = "E2",
				["models/wirebox/fasteroid/gate2x1.vmdl"] = "2×1",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x1.vmdl"] = "4×1",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
			},
			"sensor" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["models/wirebox/katlatze/chip_rectangle_logo.vmdl"] = "Logo",
				["models/wirebox/katlatze/apc.vmdl"] = "Emitter",
				["models/wirebox/fasteroid/gate2x1.vmdl"] = "2×1",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
			},
			"gyroscope" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/gyroscope.vmdl"] = "Gyro",
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
			},
			"forcer" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/apc.vmdl"] = "APC",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
			},
			"weight" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/katlatze/constant_value.vmdl"] = "Value",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
			},
			"weightscale" => new Dictionary<string, string>
			{
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/wirebox/fasteroid/gate4x1.vmdl"] = "4×1",
			},
			"keyboard" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/e2.vmdl"] = "E2",
				["models/wirebox/katlatze/chip_rectangle_logo.vmdl"] = "Logo",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/props_spytech/control_room_console01.vmdl"] = "Console",
			},
			"lightbridge" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/lightbridge.vmdl"] = "Bridge",
				["models/wirebox/katlatze/apc.vmdl"] = "Emitter",
				["models/wirebox/fasteroid/gate4x1.vmdl"] = "4×1",
			},
			"screen" => new Dictionary<string, string>
			{
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x1.vmdl"] = "4×1",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["models/props/cs_office/tv_plasma.vmdl"] = "Plasma TV",
				["models/props_phx/sp_screen.vmdl"] = "Screen",
				["models/television/flatscreen_tv.vmdl"] = "Flatscreen",
				["models/others/monitor/monitor.vmdl"] = "Monitor",
			},
			"camera" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/apc.vmdl"] = "APC",
				["models/wirebox/katlatze/gyroscope.vmdl"] = "Gyro",
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/props_spytech/security_camera.vmdl"] = "Security Cam",
			},
			_ => Models().ToDictionary( kv => "models/wirebox/" + kv.Key + ".vmdl", kv => kv.Value ),
		};

		var available = new Dictionary<string, string>();
		foreach ( var kv in raw )
		{
			if ( FileSystem.Mounted.FileExists( kv.Key + "_c" ) )
				available[kv.Key] = kv.Value;
		}
		return available;
	}

	public static void Settings( Panel body, ToolMode tool, string fallback, string selected, Action<string> pick, string category = null )
	{
		var box = body.AddChild<Panel>();
		box.Style.FlexDirection = FlexDirection.Column;
		box.Style.FlexShrink = 0;
		var heading = box.AddChild<Label>();
		heading.Text = "Choose a model";
		heading.Style.FontColor = Color.White;
		heading.Style.FontSize = 14;
		heading.Style.FontWeight = 700;
		heading.Style.MarginBottom = 6;

		var grid = box.AddChild<Panel>();
		grid.Style.FlexDirection = FlexDirection.Row;
		grid.Style.FlexWrap = Wrap.Wrap;
		grid.Style.FlexShrink = 0;
		var cells = new Dictionary<string, Panel>();
		foreach ( var model in ModelsForCategory( category ) )
		{
			var path = model.Key;
			var title = model.Value;
			var tile = grid.AddChild<Panel>();
			cells[path] = tile;
			tile.Style.Order = path == fallback ? -1 : 0;
			tile.Style.Width = 62;
			tile.Style.Height = 76;
			tile.Style.Set( "border-radius: 5px; padding-top: 3px;" );
			tile.Style.MarginRight = 4;
			tile.Style.MarginBottom = 4;
			tile.Style.FlexDirection = FlexDirection.Column;
			tile.Style.AlignItems = Align.Center;
			tile.Style.Cursor = "pointer";
			tile.Style.BackgroundColor = selected == path ? Color.Cyan.WithAlpha( 0.3f ) : Color.White.WithAlpha( 0.07f );
			var thumb = tile.AddChild<Panel>();
			thumb.Style.Width = 52;
			thumb.Style.Height = 52;
			if ( FileSystem.Mounted.FileExists( path + "_c.png" ) )
				thumb.Style.SetBackgroundImage( Texture.Load( path + "_c.png" ) );
			thumb.Style.BackgroundSizeX = Length.Percent( 100 );
			thumb.Style.BackgroundSizeY = Length.Percent( 100 );
			thumb.Style.Set( "border-radius: 3px; pointer-events: none;" );
			var label = tile.AddChild<Label>();
			label.Text = title;
			label.Style.FontColor = Color.White;
			label.Style.FontSize = 12;
			label.Style.Set( "pointer-events: none;" );
			tile.AddEventListener( "onclick", e =>
			{
				pick( path );
				foreach ( var item in cells )
					item.Value.Style.BackgroundColor = item.Key == path ? Color.Cyan.WithAlpha( 0.3f ) : Color.White.WithAlpha( 0.07f );
				e.StopPropagation();
			} );
		}

		// Keep preset editing, custom paths and each device's own controls.
		var sheet = box.AddChild<UISheet>();
		sheet.Target = Game.TypeLibrary.GetSerializedObject( tool )
			.Where( p => UISheet.PropertiesAndButtons( p ) ).ToList();
	}
}
