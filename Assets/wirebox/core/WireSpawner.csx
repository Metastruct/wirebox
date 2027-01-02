using Sandbox.UI;

/// <summary>
/// Shared helper for spawning wired props/entities from sealed ToolMode scripts.
/// Supports both native .vmdl assets and Source 1 mounted assets (mount://gmod, hl2, css).
/// </summary>
public sealed class WireSpawner
{
	public int Turns;

	public void Rotate() => Turns = (Turns + 1) % 4;

	private static readonly Dictionary<string, HashSet<string>> MountedModelCache = new( StringComparer.OrdinalIgnoreCase );

	public static bool IsMountPath( string path )
	{
		return !string.IsNullOrWhiteSpace( path ) && path.StartsWith( "mount://", StringComparison.OrdinalIgnoreCase );
	}

	public static bool IsModelAvailable( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) ) return false;

		if ( IsMountPath( path ) )
		{
			if ( !Sandbox.Mounting.MountUtility.TryParse( path, out string ident ) ) return false;
			var mount = Sandbox.Mounting.Directory.Get( ident );
			if ( mount is null || !mount.IsMounted )
			{
				MountedModelCache.Remove( ident );
				return false;
			}

			if ( !MountedModelCache.TryGetValue( ident, out var set ) )
			{
				set = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
				foreach ( var res in mount.Resources )
				{
					if ( res.Type == Sandbox.Mounting.ResourceType.Model )
						set.Add( res.Path );
				}
				MountedModelCache[ident] = set;
			}

			return set.Contains( path );
		}

		return path.EndsWith( ".vmdl", StringComparison.OrdinalIgnoreCase )
			&& FileSystem.Mounted.FileExists( path + "_c" );
	}

	public static Model ResolveModel( string path, string fallback )
	{
		if ( IsModelAvailable( path ) )
		{
			var model = Model.Load( path );
			if ( model is not null && !model.IsError && model.Physics is not null && model.Physics.Parts.Count > 0 )
				return model;
		}
		return Model.Load( fallback );
	}

	public static Texture LoadThumbnail( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) ) return null;
		if ( IsMountPath( path ) )
			return Texture.Load( "thumb:" + path );

		if ( FileSystem.Mounted.FileExists( path + "_c.png" ) )
			return Texture.Load( path + "_c.png" );

		return Texture.Load( "thumb:" + path );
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

		// Attach MountMetadata when spawning mounted Source 1 models so clients
		// without that mount see a graceful fallback and auto-mount if installed.
		if ( IsMountPath( model.Name ) && Sandbox.Mounting.MountUtility.TryParse( model.Name, out string ident ) )
		{
			var source = Sandbox.Mounting.Directory.Get( ident );
			var meta = go.AddComponent<MountMetadata>();
			meta.GameTitle = source?.Title ?? ident;
			meta.ModelPath = model.Name;
			meta.BoundsSize = model.Bounds.Size;
			meta.BoundsCenter = model.Bounds.Center;
		}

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

	public sealed class ScreenLayout
	{
		public Vector3 Position;
		public Rotation Rotation;
		public Vector2 Size;
	}

	/// <summary>
	/// Returns local position, rotation, and world-unit size for a screen WorldPanel on the given model.
	/// Flat Wirebox chips place the panel on local +Z; upright mounted TVs/monitors use calibrated +X faces.
	/// </summary>
	public static ScreenLayout GetScreenLayout( Model model )
	{
		if ( model is null || model.IsError )
		{
			return new ScreenLayout
			{
				Position = new Vector3( 0f, 0f, 1.6f ),
				Rotation = Rotation.FromPitch( -90f ),
				Size = new Vector2( 18f, 10f ),
			};
		}

		// Looking at local +X face from the front: +X is toward viewer, -Y is left, +Y is right, +Z is up.
		var known = (model.Name ?? "").ToLowerInvariant() switch
		{
			"mount://gmod/models/props_phx/rt_screen.mdl.vmdl" or
			"mount://css/models/props/cs_office/tv_plasma.mdl.vmdl" or
			"models/props/cs_office/tv_plasma.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 6.9f, -0.05f, 18.9f ),
				Rotation = Rotation.Identity,
				Size = new Vector2( 56.5f, 34.0f ),
			},
			"mount://gmod/models/xqm/panel360.mdl.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 0.7f, 0f, 0f ),
				Rotation = Rotation.Identity,
				Size = new Vector2( 34.5f, 34.5f ),
			},
			"mount://css/models/props/cs_office/computer_monitor.mdl.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 3.35f, 0.08f, 16.75f ),
				Rotation = Rotation.Identity,
				Size = new Vector2( 20.8f, 15.8f ),
			},
			"mount://hl2/models/props_lab/monitor01a.mdl.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 14.05f, -0.35f, 3.2f ),
				Rotation = Rotation.FromPitch( -2f ),
				Size = new Vector2( 17.2f, 13.8f ),
			},
			"mount://hl2/models/props_lab/monitor01b.mdl.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 6.95f, -1.05f, 0.4f ),
				Rotation = Rotation.Identity,
				Size = new Vector2( 8.8f, 8.8f ),
			},
			"mount://hl2/models/props_lab/monitor02.mdl.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 12.55f, 0.05f, 15.3f ),
				Rotation = Rotation.FromPitch( -2f ),
				Size = new Vector2( 17.0f, 13.8f ),
			},
			"mount://hl2/models/props_c17/tv_monitor01.mdl.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 7.15f, -1.9f, 0.25f ),
				Rotation = Rotation.Identity,
				Size = new Vector2( 14.2f, 11.4f ),
			},
			"mount://hl2/models/props_combine/combine_intmonitor001.mdl.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 6.55f, -1.2f, 29.0f ),
				Rotation = Rotation.Identity,
				Size = new Vector2( 22.0f, 38.0f ),
			},
			"models/sbox/office/computer_monitor_01/computer_monitor_01.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 12.95f, 0f, 14.5f ),
				Rotation = Rotation.FromPitch( -3f ),
				Size = new Vector2( 17.5f, 13.8f ),
			},
			"models/sbox/home/tv/tv.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 14.5f, 0f, 16.0f ),
				Rotation = Rotation.Identity,
				Size = new Vector2( 20.5f, 16.2f ),
			},
			"models/television/flatscreen_tv.vmdl" => new ScreenLayout
			{
				Position = new Vector3( 0, 0, 2 ),
				Rotation = Rotation.From( new Angles( -90, 0, 0 ) ),
				Size = new Vector2( 50, 30 ),
			},
			"models/others/monitor/monitor.vmdl" => new ScreenLayout
			{
				Position = new Vector3( -0.4f, -0.1f, 17.25f ),
				Rotation = Rotation.From( new Angles( -0.1f, 0, 0 ) ),
				Size = new Vector2( 37, 21 ),
			},
			_ => null,
		};

		if ( known is not null )
			return known;

		var bounds = model.Bounds;
		// Flat chip/plate: thin in Z, display on top (+Z).
		if ( bounds.Size.z <= MathF.Min( bounds.Size.x, bounds.Size.y ) * 0.75f )
		{
			return new ScreenLayout
			{
				Position = new Vector3( bounds.Center.x, bounds.Center.y, bounds.Maxs.z + 0.08f ),
				Rotation = Rotation.FromPitch( -90f ),
				Size = new Vector2( MathF.Max( 1f, bounds.Size.y * 0.94f ), MathF.Max( 1f, bounds.Size.x * 0.94f ) ),
			};
		}

		// Upright prop fallback: display on front (+X) face.
		return new ScreenLayout
		{
			Position = new Vector3( bounds.Maxs.x + 0.12f, bounds.Center.y, bounds.Center.z ),
			Rotation = Rotation.Identity,
			Size = new Vector2( MathF.Max( 4f, bounds.Size.y * 0.85f ), MathF.Max( 4f, bounds.Size.z * 0.8f ) ),
		};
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
	/// Mounted Source 1 models (GMod, HL2, CSS) and parent-game models are included automatically when available.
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
				["models/sbox/industrial/big_button/big_button.vmdl"] = "Big Button",
				["models/sbox/industrial/big_button/big_button_2.vmdl"] = "Round Btn",
				["models/sbox/industrial/modular_pipe_kit/m_pipe_valve_lever.vmdl"] = "Lever",
				["models/sbox/industrial/modular_pipe_kit/m_pipe_valve_leversmall.vmdl"] = "Small Lever",
				["mount://gmod/models/dav0r/buttons/button.mdl.vmdl"] = "GMod Btn",
				["mount://gmod/models/dav0r/buttons/switch.mdl.vmdl"] = "Switch",
				["mount://gmod/models/maxofs2d/button_01.mdl.vmdl"] = "Btn 01",
				["mount://gmod/models/maxofs2d/button_02.mdl.vmdl"] = "Btn 02",
				["mount://gmod/models/maxofs2d/button_03.mdl.vmdl"] = "Btn 03",
				["mount://gmod/models/maxofs2d/button_04.mdl.vmdl"] = "Btn 04",
				["mount://gmod/models/maxofs2d/button_05.mdl.vmdl"] = "Btn 05",
				["mount://gmod/models/maxofs2d/button_06.mdl.vmdl"] = "Btn 06",
				["mount://gmod/models/maxofs2d/button_slider.mdl.vmdl"] = "Slider",
				["mount://gmod/models/xqm/button1.mdl.vmdl"] = "XQM S",
				["mount://gmod/models/xqm/button2.mdl.vmdl"] = "XQM M",
				["mount://gmod/models/xqm/button3.mdl.vmdl"] = "XQM L",
				["mount://hl2/models/props_lab/keypad.mdl.vmdl"] = "Keypad",
				["mount://hl2/models/props_combine/combinebutton.mdl.vmdl"] = "Combine",
				["mount://hl2/models/props_citizen_tech/firetrap_buttonpad.mdl.vmdl"] = "Button Pad",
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
				["models/sbox/industrial/wiring/wiring_junction_small.vmdl"] = "Junction S",
				["models/sbox/industrial/wiring/wiring_junction_wide.vmdl"] = "Junction W",
				["models/sbox/office/computer_drive_unit/computer_drive_unit.vmdl"] = "PC Tower",
				["models/sbox/industrial/parts_drawers/parts_drawers.vmdl"] = "Parts Box",
				["mount://hl2/models/props_lab/reciever01a.mdl.vmdl"] = "Receiver A",
				["mount://hl2/models/props_lab/reciever01b.mdl.vmdl"] = "Receiver B",
				["mount://hl2/models/props_lab/reciever01c.mdl.vmdl"] = "Receiver C",
				["mount://hl2/models/props_lab/reciever01d.mdl.vmdl"] = "Receiver D",
				["mount://hl2/models/props_c17/consolebox01a.mdl.vmdl"] = "Console 1",
				["mount://hl2/models/props_c17/consolebox03a.mdl.vmdl"] = "Console 3",
				["mount://hl2/models/props_c17/consolebox05a.mdl.vmdl"] = "Console 5",
			},
			"sensor" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["models/wirebox/katlatze/chip_rectangle_logo.vmdl"] = "Logo",
				["models/wirebox/katlatze/apc.vmdl"] = "Emitter",
				["models/wirebox/fasteroid/gate2x1.vmdl"] = "2×1",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/sbox/industrial/wiring/wiring_junction_small.vmdl"] = "Junction S",
				["models/sbox/street/cctv_globe/cctv_globe.vmdl"] = "CCTV Globe",
				["models/sbox/home/clock_01/clock_01.vmdl"] = "Wall Clock",
				["mount://gmod/models/maxofs2d/hover_plate.mdl.vmdl"] = "Plate",
				["mount://hl2/models/props_lab/reciever01d.mdl.vmdl"] = "Receiver D",
				["mount://hl2/models/props_lab/reciever01c.mdl.vmdl"] = "Receiver C",
				["mount://hl2/models/props_combine/breenclock.mdl.vmdl"] = "Breen Clock",
			},
			"gyroscope" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/gyroscope.vmdl"] = "Gyro",
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["entities/hoverball/hoverball_morph.vmdl"] = "Hoverball",
				["models/sbox/street/cctv_globe/cctv_globe.vmdl"] = "Globe",
				["models/sbox/home/clock_01/clock_01.vmdl"] = "Wall Clock",
				["mount://gmod/models/maxofs2d/hover_rings.mdl.vmdl"] = "Rings",
				["mount://gmod/models/maxofs2d/hover_classic.mdl.vmdl"] = "Sphere",
				["mount://hl2/models/props_c17/clock01.mdl.vmdl"] = "Clock",
			},
			"forcer" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/apc.vmdl"] = "APC",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/sbox/industrial/thrusters/thruster_small.vmdl"] = "Thruster S",
				["models/sbox/industrial/thrusters/thruster_medium.vmdl"] = "Thruster M",
				["models/sbox/industrial/thrusters/thruster_large.vmdl"] = "Thruster L",
				["models/sbox/office/studio_light_projector/studio_light_projector.vmdl"] = "Studio Proj",
				["entities/hoverball/hoverball_morph.vmdl"] = "Hoverball",
				["mount://gmod/models/maxofs2d/thruster_projector.mdl.vmdl"] = "Projector",
				["mount://gmod/models/maxofs2d/thruster_propeller.mdl.vmdl"] = "Propeller",
				["mount://gmod/models/maxofs2d/hover_basic.mdl.vmdl"] = "GMod Hover",
				["mount://gmod/models/maxofs2d/hover_plate.mdl.vmdl"] = "Hover Plate",
			},
			"weight" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["models/wirebox/katlatze/constant_value.vmdl"] = "Value",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/sbox/industrial/gas_cylinder/gas_cylinder_01b.vmdl"] = "Gas Cyl",
				["models/sbox/industrial/fire_extinguisher/fire_extinguisher.vmdl"] = "Extinguisher",
				["models/sbox/home/plastic_bucket/plastic_bucket_a_open.vmdl"] = "Bucket",
				["models/sbox/warehouse/oil_drums/oil_drum_a.vmdl"] = "Oil Drum",
				["mount://gmod/models/hunter/plates/plate025x025.mdl.vmdl"] = "Plate 0.25",
				["mount://gmod/models/hunter/plates/plate05x05.mdl.vmdl"] = "Plate 0.5",
				["mount://gmod/models/props_phx/construct/metal_plate1.mdl.vmdl"] = "Metal 1×1",
				["mount://hl2/models/props_junk/metalbucket01a.mdl.vmdl"] = "HL2 Bucket",
			},
			"weightscale" => new Dictionary<string, string>
			{
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/wirebox/fasteroid/gate4x1.vmdl"] = "4×1",
				["models/sbox/bathroom/bathroomprops/bathroom_scales/bathroom_scales.vmdl"] = "Bath Scale",
				["models/sbox/warehouse/wooden_pallet/pallet.vmdl"] = "Pallet",
				["models/sbox/shop/kickstool/kickstool.vmdl"] = "Kickstool",
				["mount://gmod/models/hunter/plates/plate05x05.mdl.vmdl"] = "Plate 0.5",
				["mount://gmod/models/hunter/plates/plate05x1.mdl.vmdl"] = "Plate 0.5×1",
				["mount://gmod/models/hunter/plates/plate1x1.mdl.vmdl"] = "Plate 1×1",
				["mount://gmod/models/props_phx/construct/metal_plate1.mdl.vmdl"] = "Metal 1×1",
				["mount://gmod/models/props_phx/construct/metal_plate1x2.mdl.vmdl"] = "Metal 1×2",
			},
			"keyboard" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/e2.vmdl"] = "E2",
				["models/wirebox/katlatze/chip_rectangle_logo.vmdl"] = "Logo",
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/sbox/office/computer_keyboard/computer_keyboard.vmdl"] = "s&box KB",
				["models/sbox/shop/cash_register/cash_register.vmdl"] = "Register",
				["mount://hl2/models/props_c17/computer01_keyboard.mdl.vmdl"] = "Keyboard",
				["mount://css/models/props/cs_office/computer_keyboard.mdl.vmdl"] = "Office KB",
				["mount://hl2/models/props_combine/breenconsole.mdl.vmdl"] = "Breen Desk",
				["mount://hl2/models/props_c17/consolebox01a.mdl.vmdl"] = "Console",
			},
			"lightbridge" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/lightbridge.vmdl"] = "Bridge",
				["models/wirebox/katlatze/apc.vmdl"] = "Emitter",
				["models/wirebox/fasteroid/gate4x1.vmdl"] = "4×1",
				["models/sbox/industrial/industrial_strip_light/industrial_strip_light.vmdl"] = "Strip Light",
				["models/sbox/industrial/thrusters/thruster_small.vmdl"] = "Thruster S",
				["models/sbox/office/studio_light_projector/studio_light_projector.vmdl"] = "Studio Proj",
				["mount://gmod/models/maxofs2d/thruster_projector.mdl.vmdl"] = "Projector",
				["mount://gmod/models/hunter/plates/plate05x1.mdl.vmdl"] = "Plate 0.5×1",
			},
			"screen" => new Dictionary<string, string>
			{
				["models/wirebox/fasteroid/gate4x2.vmdl"] = "4×2",
				["models/wirebox/fasteroid/gate2x2.vmdl"] = "2×2",
				["models/wirebox/fasteroid/gate4x1.vmdl"] = "4×1",
				["models/wirebox/katlatze/chip_rectangle.vmdl"] = "Chip",
				["models/sbox/office/computer_monitor_01/computer_monitor_01.vmdl"] = "s&box Mon",
				["models/sbox/home/tv/tv.vmdl"] = "s&box TV",
				["mount://gmod/models/props_phx/rt_screen.mdl.vmdl"] = "RT Screen",
				["mount://gmod/models/xqm/panel360.mdl.vmdl"] = "XQM Panel",
				["mount://css/models/props/cs_office/tv_plasma.mdl.vmdl"] = "Plasma TV",
				["mount://css/models/props/cs_office/computer_monitor.mdl.vmdl"] = "Office Mon",
				["mount://hl2/models/props_lab/monitor01a.mdl.vmdl"] = "Monitor A",
				["mount://hl2/models/props_lab/monitor01b.mdl.vmdl"] = "Monitor B",
				["mount://hl2/models/props_lab/monitor02.mdl.vmdl"] = "Monitor 02",
				["mount://hl2/models/props_c17/tv_monitor01.mdl.vmdl"] = "CRT TV",
				["mount://hl2/models/props_combine/combine_intmonitor001.mdl.vmdl"] = "Combine TV",
				["models/television/flatscreen_tv.vmdl"] = "Flatscreen",
				["models/others/monitor/monitor.vmdl"] = "Monitor",
			},
			"camera" => new Dictionary<string, string>
			{
				["models/wirebox/katlatze/apc.vmdl"] = "APC",
				["models/wirebox/katlatze/gyroscope.vmdl"] = "Gyro",
				["models/wirebox/katlatze/chip_square.vmdl"] = "Square",
				["entities/camera/model/camera_entity.vmdl"] = "s&box Cam",
				["models/sbox/street/cctv_globe/cctv_globe.vmdl"] = "CCTV Globe",
				["models/sbox/office/studio_light_projector/studio_light_projector.vmdl"] = "Studio Proj",
				["mount://gmod/models/dav0r/camera.mdl.vmdl"] = "GMod Cam",
				["mount://gmod/models/maxofs2d/camera.mdl.vmdl"] = "Mini Cam",
				["mount://css/models/props/cs_office/projector.mdl.vmdl"] = "Projector",
			},
			_ => Models().ToDictionary( kv => "models/wirebox/" + kv.Key + ".vmdl", kv => kv.Value ),
		};

		var available = new Dictionary<string, string>();
		foreach ( var kv in raw )
		{
			if ( IsModelAvailable( kv.Key ) )
				available[kv.Key] = kv.Value;
		}
		return available;
	}

	public static void Settings( Panel body, ToolMode tool, string fallback, string selected, Action<string> pick, string category = null )
	{
		// Match base game's UISheet + UIResourceGrid layout (sheet-group > header + 3-column scrollable grid).
		var group = body.AddChild<Panel>( "sheet-group" );
		var header = group.AddChild<Panel>( "header" );
		var heading = header.AddChild<Label>( "title" );
		heading.Text = "Model";

		var models = ModelsForCategory( category );
		var grid = group.AddChild<Panel>();
		grid.Style.Set(
			"display: grid; grid-template-columns: repeat(3, 1fr); align-content: flex-start; " +
			"padding: 3px; gap: 3px; border: 1px solid rgba(128, 128, 128, 0.25); " +
			"border-radius: 4px; pointer-events: all;"
		);
		if ( models.Count > 9 )
		{
			grid.Style.Set( "max-height: 278px; overflow-y: scroll; scrollbar-gutter: stable;" );
		}

		var cells = new Dictionary<string, Panel>();
		foreach ( var model in models )
		{
			var path = model.Key;
			var title = model.Value;
			var tile = grid.AddChild<Panel>( "resource-cell" );
			cells[path] = tile;
			tile.Tooltip = title;
			tile.Style.Order = path == fallback ? -1 : 0;
			tile.Style.Set(
				"width: 100%; aspect-ratio: 1; align-self: flex-start; " +
				"background-size: cover; background-position: center; background-repeat: no-repeat; " +
				"border-radius: 4px; overflow: hidden; cursor: pointer; " +
				"flex-direction: column; justify-content: flex-end; align-items: stretch;"
			);

			var isSelected = selected == path;
			tile.SetClass( "selected", isSelected );
			tile.Style.Set( isSelected
				? "background-color: rgba(50, 115, 235, 0.25); border: 2px solid #3273eb;"
				: "background-color: rgba(128, 128, 128, 0.14); border: 1px solid rgba(128, 128, 128, 0.18);" );

			var thumbTex = LoadThumbnail( path );
			if ( thumbTex is not null && thumbTex.IsValid() )
				tile.Style.SetBackgroundImage( thumbTex );

			var label = tile.AddChild<Label>();
			label.Text = title;
			label.Style.Set(
				"width: 100%; text-align: center; font-size: 11px; font-weight: 600; " +
				"color: #ffffff; background-color: rgba(0, 0, 0, 0.58); padding: 2px 3px; " +
				"text-overflow: ellipsis; white-space: nowrap; overflow: hidden; pointer-events: none;"
			);

			tile.AddEventListener( "onclick", e =>
			{
				pick( path );
				foreach ( var item in cells )
				{
					var active = item.Key == path;
					item.Value.SetClass( "selected", active );
					item.Value.Style.Set( active
						? "background-color: rgba(50, 115, 235, 0.25); border: 2px solid #3273eb;"
						: "background-color: rgba(128, 128, 128, 0.14); border: 1px solid rgba(128, 128, 128, 0.18);" );
				}
				e.StopPropagation();
			} );
		}

		// Keep preset editing, custom paths and each device's own controls in a sibling UISheet.
		var props = Game.TypeLibrary.GetSerializedObject( tool )
			.Where( p => UISheet.PropertiesAndButtons( p ) ).ToList();
		if ( props.Count > 0 )
		{
			var propsGroup = body.AddChild<Panel>( "sheet-group" );
			var propsHeader = propsGroup.AddChild<Panel>( "header" );
			var propsTitle = propsHeader.AddChild<Label>( "title" );
			propsTitle.Text = "Settings";
			var sheet = propsGroup.AddChild<UISheet>();
			sheet.Target = props;
		}
	}
}
