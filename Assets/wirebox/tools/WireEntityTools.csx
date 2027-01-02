using Sandbox.UI;

[Title( "Wire Button" )]
[Icon( "radio_button_checked" )]
[ClassName( "wire_button" )]
[Group( "Wirebox" )]
public sealed class WireButtonTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/button.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Title( "Toggle Mode" )] public bool IsToggle { get; set; } = false;
	[Property, Title( "Value On" )] public float ValueOn { get; set; } = 1f;
	[Property, Title( "Value Off" )] public float ValueOff { get; set; } = 0f;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Button", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "button" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, IsToggle, ValueOn, ValueOff ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, bool isToggle, float valueOn, float valueOff )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;

		// Match base ButtonTool: multi-part skinned buttons (like big_button) use
		// SkinnedModelRenderer + BoxCollider + Rigidbody instead of Prop/ModelPhysics
		// so the cap bone stays rigidly attached and animates cleanly.
		var model = WireSpawner.ResolveModel( modelPath, DefaultModel );
		GameObject go;
		if ( model.Physics is not null && model.Physics.Parts.Count > 1 && model.BoneCount > 1 )
		{
			var transform = WireSpawner.Placement( model, point, turns );
			go = new GameObject( false, "Wire Button" );
			go.Tags.Add( "removable" );
			go.Tags.Add( "solid" );
			go.WorldTransform = transform;

			var sk = go.AddComponent<SkinnedModelRenderer>();
			sk.Model = model;
			sk.CreateBoneObjects = true;

			var col = go.AddComponent<BoxCollider>();
			col.Center = model.PhysicsBounds.Center;
			col.Scale = model.PhysicsBounds.Size;

			go.AddComponent<Rigidbody>();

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
		}
		else
		{
			go = WireSpawner.CreateProp( "Wire Button", modelPath, DefaultModel, turns, point, noWeld );
		}

		var btn = go.AddComponent<WireButtonComponent>();
		btn.IsToggle = isToggle; btn.ValueOn = valueOn; btn.ValueOff = valueOff;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Button" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire GPS" )]
[Icon( "my_location" )]
[ClassName( "wire_gps" )]
[Group( "Wirebox" )]
public sealed class WireGPSTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/chip_square.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire GPS", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "sensor" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire GPS", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireGPSComponent>();
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire GPS" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Gyroscope" )]
[Icon( "explore" )]
[ClassName( "wire_gyroscope" )]
[Group( "Wirebox" )]
public sealed class WireGyroscopeTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/gyroscope.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Title( "Output -180 to 180" )] public bool Out180 { get; set; } = false;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Gyroscope", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "gyroscope" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, Out180 ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, bool out180 )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Gyroscope", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireGyroscopeComponent>().Out180 = out180;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Gyroscope" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Speedometer" )]
[Icon( "speed" )]
[ClassName( "wire_speedometer" )]
[Group( "Wirebox" )]
public sealed class WireSpeedometerTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/chip_square.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Title( "Local Space XYZ" )] public bool LocalSpace { get; set; } = false;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Speedometer", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "sensor" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, LocalSpace ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, bool localSpace )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Speedometer", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireSpeedometerComponent>().LocalSpace = localSpace;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Speedometer" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Ranger" )]
[Icon( "straighten" )]
[ClassName( "wire_ranger" )]
[Group( "Wirebox" )]
public sealed class WireRangerTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/chip_rectangle.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Range( 10, 4096 ), Title( "Length" )] public float Length { get; set; } = 100;
	[Property, Title( "Show Beam" )] public bool ShowBeam { get; set; } = true;
	[Property, Title( "Hit World" )] public bool HitWorld { get; set; } = true;
	[Property, Title( "Hit Water" )] public bool HitWater { get; set; } = false;
	[Property, Title( "Hit Players" )] public bool HitPlayers { get; set; } = true;
	[Property, Title( "Default Zero" )] public bool DefaultZero { get; set; } = true;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Ranger", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "sensor" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, Length, ShowBeam, HitWorld, HitWater, HitPlayers, DefaultZero ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, float length, bool showBeam, bool hitWorld, bool hitWater, bool hitPlayers, bool defaultZero )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Ranger", modelPath, DefaultModel, turns, point, noWeld );
		var r = go.AddComponent<WireRangerComponent>();
		r.Length = length; r.ShowBeam = showBeam; r.HitWorld = hitWorld; r.HitWater = hitWater; r.HitPlayers = hitPlayers; r.DefaultZero = defaultZero;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Ranger" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Forcer" )]
[Icon( "air" )]
[ClassName( "wire_forcer" )]
[Group( "Wirebox" )]
public sealed class WireForcerTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/apc.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Range( 10, 2048 ), Title( "Length" )] public float Length { get; set; } = 100;
	[Property, Range( 0.1f, 100f ), Title( "Multiplier" )] public float Multiplier { get; set; } = 1f;
	[Property, Title( "Show Beam" )] public bool ShowBeam { get; set; } = true;
	[Property, Title( "Ignore Mass" )] public bool IgnoreMass { get; set; } = true;
	[Property, Title( "Apply Reaction Force" )] public bool Reaction { get; set; } = false;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Forcer", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "forcer" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, Length, Multiplier, ShowBeam, IgnoreMass, Reaction ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, float length, float multiplier, bool showBeam, bool ignoreMass, bool reaction )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Forcer", modelPath, DefaultModel, turns, point, noWeld );
		var f = go.AddComponent<WireForcerComponent>();
		f.Length = length; f.Multiplier = multiplier; f.ShowBeam = showBeam; f.IgnoreMass = ignoreMass; f.Reaction = reaction;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Forcer" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Weight" )]
[Icon( "fitness_center" )]
[ClassName( "wire_weight" )]
[Group( "Wirebox" )]
public sealed class WireWeightTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/chip_square.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Range( -5000, 5000 ), Title( "Weight" )] public float Weight { get; set; } = 100;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Weight", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "weight" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, Weight ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, float weight )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Weight", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireWeightComponent>().Weight = weight;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Weight" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Weight Scale" )]
[Icon( "scale" )]
[ClassName( "wire_weightscale" )]
[Group( "Wirebox" )]
public sealed class WireWeightScaleTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/fasteroid/gate2x2.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Range( 10, 512 ), Title( "Scan Height" )] public float Length { get; set; } = 40;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Weight Scale", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "weightscale" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, Length ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, float length )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Weight Scale", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireWeightScaleComponent>().Length = length;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Weight Scale" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Keyboard" )]
[Icon( "keyboard" )]
[ClassName( "wire_keyboard" )]
[Group( "Wirebox" )]
public sealed class WireKeyboardTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/e2.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Keyboard", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "keyboard" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Keyboard", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireKeyboardComponent>();
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Keyboard" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Light Bridge" )]
[Icon( "linear_scale" )]
[ClassName( "wire_lightbridge" )]
[Group( "Wirebox" )]
public sealed class WireLightBridgeTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/lightbridge.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Light Bridge", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "lightbridge" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Light Bridge", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireLightBridgeComponent>();
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Light Bridge" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Digital Screen" )]
[Icon( "tv" )]
[ClassName( "wire_digitalscreen" )]
[Group( "Wirebox" )]
public sealed class WireDigitalScreenTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/fasteroid/gate4x2.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Title( "Label Prefix" )] public string LabelPrefix { get; set; } = "Wire Screen: ";

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Digital Screen", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "screen" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, LabelPrefix ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, string labelPrefix )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Digital Screen", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireDigitalScreenComponent>().LabelPrefix = labelPrefix ?? "Wire Screen: ";
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Digital Screen" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Camera" )]
[Icon( "videocam" )]
[ClassName( "wire_camera" )]
[Group( "Wirebox" )]
public sealed class WireCameraTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/apc.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;
	[Property, Range( 10, 150 ), Title( "FOV" )] public float FOV { get; set; } = 90f;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Camera", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "camera" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld, FOV ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, float fov )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Camera", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireCameraComponent>().FOV = fov;
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Camera" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}

[Title( "Wire Camera Screen" )]
[Icon( "monitor" )]
[ClassName( "wire_camerascreen" )]
[Group( "Wirebox" )]
public sealed class WireCameraScreenTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/fasteroid/gate4x2.vmdl";
	public override bool UseSnapGrid => true;
	[Property, Title( "Model" )] public string ModelPath { get; set; } = DefaultModel;

	protected override void OnStart() { base.OnStart(); RegisterAction( ToolInput.Primary, () => "Place Wire Camera Screen", () => Place( false ) ); RegisterAction( ToolInput.Secondary, () => "Place Unwelded", () => Place( true ) ); }
	private WireSpawner mount = new();
	public void BuildSettingsSheet( Panel body ) => WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "screen" );
	public override string ReloadAction => "Rotate 90°";
	public override void OnControl() { base.OnControl(); mount.Preview( ModelPath, DefaultModel, TraceSelect() ); }
	void Place( bool noWeld ) { var p = TraceSelect(); if ( !p.IsValid() ) return; SpawnHost( p, ModelPath, mount.Turns, noWeld ); ShootEffects( p ); }

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() || !FireToolAction( input ) ) return;
		var go = WireSpawner.CreateProp( "Wire Camera Screen", modelPath, DefaultModel, turns, point, noWeld );
		go.AddComponent<WireCameraScreenComponent>();
		ApplyPhysicsProperties( go ); SetOwner( go ); go.NetworkSpawn( true, null ); Track( go ); AddUndoObject( go, "Wire Camera Screen" ); CheckContraptionStats( point.GameObject ); FirePostToolAction( input );
	}
}
