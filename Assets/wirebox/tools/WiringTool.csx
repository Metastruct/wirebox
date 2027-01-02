using Sandbox.UI;

[Title( "Wiring" )]
[Icon( "cable" )]
[ClassName( "wire_wiring" )]
[Group( "Wirebox" )]
public sealed class WiringTool : ToolMode, ICustomSettingsSheet
{
	[Hide, Sync]
	public float Slack { get; set; } = 0.0f;

	[Hide, Sync]
	public float WireRadius { get; set; } = 0.6f;

	[Hide, Sync]
	public bool Rigid { get; set; } = false;

	[Hide, Sync]
	public Color WireColor { get; set; } = Color.Cyan;

	[Hide]
	public string MaterialPath { get; set; } = RopeLook.RopeMaterial;

	[Property, Sync, Group( "Wire" ), Title( "Invisible Wire" ), Order( 200 )]
	public bool InvisibleWire { get; set; } = false;

	[Property, Group( "Wire" ), Title( "Preview Line" ), Order( 201 )]
	public bool ShowPreview { get; set; } = true;

	[Property, Group( "Wire" ), Title( "Port Overlay" ), Order( 202 )]
	public bool ShowPortOverlay { get; set; } = true;

	[Button( "Open Wire Gates" ), Group( "Wire" ), Order( 203 )]
	public void OpenWireGates() => Toolgun?.SetToolMode( "wire_gate" );

	[Button( "Open Wire Debugger" ), Group( "Wire" ), Order( 204 )]
	public void OpenWireDebugger() => Toolgun?.SetToolMode( "wire_debugger" );

	public override bool UseSnapGrid => true;

	private GameObject ropeProxyGo;
	private RopeTool ropeProxy;

	private GameObject selectedInputEnt;
	private SelectionPoint selectedInputPoint;
	private string selectedInputName;
	private int inputPortIndex;
	private int outputPortIndex;

	private string[] hoveredInputs = [];
	private string[] hoveredOutputs = [];
	private bool IsSelectingOutput() => selectedInputEnt.IsValid();

	public override string Description => IsSelectingOutput()
		? "Select an Output port to connect the wire."
		: "Select an Input port on a wired entity. Scroll or Right-Click to cycle ports.";

	public override string PrimaryAction => IsSelectingOutput() ? "Connect Output" : "Select Input";
	public override string SecondaryAction => IsSelectingOutput() ? "Next Output" : "Next Input";
	public override string ReloadAction => IsSelectingOutput() ? "Cancel" : "Disconnect Input";
	public override string MenuAction => Input.Down( "run" ) ? "Wire Debugger" : "Wire Gates";

	private RopeTool EnsureRopeProxy()
	{
		if ( ropeProxy.IsValid() ) return ropeProxy;

		ropeProxyGo = new GameObject( false, "wire_rope_proxy" );
		ropeProxyGo.NetworkMode = NetworkMode.Never;
		ropeProxyGo.Flags |= GameObjectFlags.Hidden | GameObjectFlags.NotSaved;
		ropeProxy = ropeProxyGo.AddComponent<RopeTool>( false );
		ropeProxy.Slack = Slack;
		ropeProxy.Radius = Math.Clamp( WireRadius, 0.5f, 5f );
		ropeProxy.Rigid = Rigid;
		ropeProxy.Tint = WireColor;
		ropeProxy.MaterialPath = string.IsNullOrWhiteSpace( MaterialPath ) ? RopeLook.RopeMaterial : MaterialPath;
		return ropeProxy;
	}

	private void SyncFromRopeProxy()
	{
		if ( !ropeProxy.IsValid() ) return;
		Slack = ropeProxy.Slack;
		WireRadius = ropeProxy.Radius;
		Rigid = ropeProxy.Rigid;
		WireColor = ropeProxy.Tint;
		if ( !string.IsNullOrWhiteSpace( ropeProxy.MaterialPath ) )
			MaterialPath = ropeProxy.MaterialPath;
	}

	public void BuildSettingsSheet( Panel body )
	{
		// Exact base-game RopeTool settings sheet (Slack, Radius, Rigid, Material with live 3D previews + Browse, Tint).
		var proxy = EnsureRopeProxy();
		var ropeSheet = body.AddChild<UISheet>();
		ropeSheet.PropertyFilter = UISheet.PropertiesAndButtons;
		ropeSheet.Target = proxy;

		// Expanded with Wire-specific settings and shortcuts.
		var wireProps = Game.TypeLibrary.GetSerializedObject( this )
			.Where( p => UISheet.PropertiesAndButtons( p ) ).ToList();
		if ( wireProps.Count > 0 )
		{
			var wireSheet = body.AddChild<UISheet>();
			wireSheet.Target = wireProps;
		}
	}

	protected override void OnStart()
	{
		base.OnStart();
		RegisterAction( ToolInput.Primary, () => PrimaryAction, OnPrimary );
		RegisterAction( ToolInput.Secondary, () => SecondaryAction, OnSecondary );
		RegisterAction( ToolInput.Reload, () => ReloadAction, OnReload );
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		SyncFromRopeProxy();
	}

	public override void OnControl()
	{
		SyncFromRopeProxy();

		if ( Input.Pressed( "ToolMenu" ) )
		{
			Toolgun.SetToolMode( Input.Down( "run" ) ? "wire_debugger" : "wire_gate" );
			return;
		}
		var point = TraceSelect();
		UpdateHoveredPorts( point );
		if ( ShowPreview && IsSelectingOutput() && selectedInputPoint.IsValid() && point.IsValid() )
		{
			DebugOverlay.Line( selectedInputPoint.WorldPosition(), point.WorldPosition(), WireColor.WithAlpha( 0.85f ) );
		}
		if ( ShowPortOverlay )
		{
			DrawPortOverlay();
		}
		base.OnControl();
	}

	protected override void OnDisabled()
	{
		ResetSelection();
		base.OnDisabled();
	}

	protected override void OnDestroy()
	{
		if ( ropeProxyGo.IsValid() ) ropeProxyGo.Destroy();
		ropeProxyGo = null;
		ropeProxy = null;
		base.OnDestroy();
	}

	void ResetSelection()
	{
		selectedInputEnt = null;
		selectedInputPoint = default;
		selectedInputName = null;
		inputPortIndex = 0;
		outputPortIndex = 0;
		hoveredInputs = [];
		hoveredOutputs = [];
	}

	void UpdateHoveredPorts( SelectionPoint point )
	{
		var wheel = Input.MouseWheel.y.FloorToInt();

		if ( IsSelectingOutput() )
		{
			var inputComp = selectedInputEnt.GetComponentInParent<WireNode>();
			hoveredInputs = inputComp.IsValid() ? inputComp.GetInputNames( true ) : [];

			var outComp = point.IsValid() ? point.GameObject.GetComponentInParent<WireNode>() : null;
			if ( outComp.IsValid() )
			{
				var names = outComp.GetOutputNames( true );
				hoveredOutputs = names;
				outputPortIndex = names.Length > 0 ? (outputPortIndex - wheel + names.Length) % names.Length : 0;
			}
			else
			{
				hoveredOutputs = [];
			}
		}
		else
		{
			var inComp = point.IsValid() ? point.GameObject.GetComponentInParent<WireNode>() : null;
			if ( inComp.IsValid() )
			{
				var names = inComp.GetInputNames( true );
				hoveredInputs = names;
				inputPortIndex = names.Length > 0 ? (inputPortIndex - wheel + names.Length) % names.Length : 0;
				hoveredOutputs = inComp.GetOutputNames( true );
			}
			else
			{
				hoveredInputs = [];
				hoveredOutputs = [];
			}
		}
	}

	void DrawPortOverlay()
	{
		if ( hoveredInputs.Length == 0 && hoveredOutputs.Length == 0 ) return;

		var x = Screen.Width * 0.5f + 32f;
		var y = Screen.Height * 0.5f - 20f;

		if ( hoveredInputs.Length > 0 )
		{
			DebugOverlay.ScreenText( new Vector2( x, y ), "INPUTS", 14, color: new Color( 0.2f, 0.7f, 1f ) );
			y += 18f;
			for ( int i = 0; i < hoveredInputs.Length; i++ )
			{
				var prefix = i == inputPortIndex ? "> " : "  ";
				var col = i == inputPortIndex ? Color.Cyan : Color.White.WithAlpha( 0.8f );
				DebugOverlay.ScreenText( new Vector2( x, y ), prefix + hoveredInputs[i], 13, color: col );
				y += 16f;
			}
			y += 8f;
		}

		if ( hoveredOutputs.Length > 0 )
		{
			DebugOverlay.ScreenText( new Vector2( x, y ), "OUTPUTS", 14, color: new Color( 0.3f, 0.95f, 0.45f ) );
			y += 18f;
			for ( int i = 0; i < hoveredOutputs.Length; i++ )
			{
				var prefix = i == outputPortIndex ? "> " : "  ";
				var col = i == outputPortIndex ? Color.Green : Color.White.WithAlpha( 0.8f );
				DebugOverlay.ScreenText( new Vector2( x, y ), prefix + hoveredOutputs[i], 13, color: col );
				y += 16f;
			}
		}
	}

	void OnPrimary()
	{
		var point = TraceSelect();
		if ( !point.IsValid() || point.IsWorld ) return;

		if ( !IsSelectingOutput() )
		{
			var inComp = point.GameObject.GetComponentInParent<WireNode>();
			if ( !inComp.IsValid() ) return;

			var names = inComp.GetInputNames();
			if ( names.Length == 0 ) return;

			inputPortIndex = Math.Clamp( inputPortIndex, 0, names.Length - 1 );
			selectedInputEnt = inComp.GameObject;
			selectedInputPoint = point;
			selectedInputName = names[inputPortIndex];
			outputPortIndex = 0;
			ShootEffects( point );
		}
		else
		{
			var outComp = point.GameObject.GetComponentInParent<WireNode>();
			if ( !outComp.IsValid() ) return;

			var outNames = outComp.GetOutputNames();
			if ( outNames.Length == 0 ) return;

			outputPortIndex = Math.Clamp( outputPortIndex, 0, outNames.Length - 1 );
			var outputName = outNames[outputPortIndex];
			var outGo = outComp.GameObject;
			var inPos = selectedInputPoint.IsValid() ? selectedInputPoint.WorldPosition() : selectedInputEnt.WorldPosition;

			SyncFromRopeProxy();
			ConnectWireHost( selectedInputEnt, inPos, outGo, point.WorldPosition(), outputName, selectedInputName, WireColor, WireRadius, Slack, Rigid, MaterialPath, InvisibleWire );
			ShootEffects( point );
			ResetSelection();
		}
	}

	void OnSecondary()
	{
		var dir = Input.Down( "run" ) ? -1 : 1;
		if ( IsSelectingOutput() )
		{
			if ( hoveredOutputs.Length > 0 )
				outputPortIndex = (outputPortIndex + dir + hoveredOutputs.Length) % hoveredOutputs.Length;
		}
		else
		{
			if ( hoveredInputs.Length > 0 )
				inputPortIndex = (inputPortIndex + dir + hoveredInputs.Length) % hoveredInputs.Length;
		}
	}

	void OnReload()
	{
		if ( IsSelectingOutput() )
		{
			ResetSelection();
			return;
		}

		var point = TraceSelect();
		if ( !point.IsValid() || point.IsWorld ) return;

		var inComp = point.GameObject.GetComponentInParent<WireNode>();
		if ( !inComp.IsValid() ) return;

		var names = inComp.GetInputNames();
		if ( names.Length == 0 ) return;

		inputPortIndex = Math.Clamp( inputPortIndex, 0, names.Length - 1 );
		DisconnectWireHost( inComp.GameObject, names[inputPortIndex] );
		ShootEffects( point );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void ConnectWireHost( GameObject inputGo, Vector3 inputPos, GameObject outputGo, Vector3 outputPos, string outputName, string inputName, Color color, float radius, float slack, bool rigid, string materialPath, bool invisible )
	{
		if ( !inputGo.IsValid() || !outputGo.IsValid() ) return;
		if ( !CanTarget( inputGo ) || !CanTarget( outputGo ) ) return;
		var inComp = inputGo.GetComponent<WireNode>();
		var outComp = outputGo.GetComponent<WireNode>();
		if ( !inComp.IsValid() || !outComp.IsValid() ) return;
		if ( string.IsNullOrEmpty( inputName ) || string.IsNullOrEmpty( outputName ) ) return;
		if ( inComp.GetInput( inputName ) is null || outComp.GetOutput( outputName ) is null ) return;
		if ( !float.IsFinite( radius ) || !float.IsFinite( slack ) ) return;

		radius = Math.Clamp( radius, 0.2f, 5f );
		slack = Math.Clamp( slack, -500f, 500f );

		outComp.WireConnect( inputGo, outputName, inputName );

		if ( inComp.inputs.TryGetValue( inputName, out var wireInput ) )
		{
			wireInput.AttachRope?.Destroy();
			wireInput.AttachRope = null;

			if ( !invisible )
			{
				var cable = WireCable.Create( inputGo, inputPos, outputGo, outputPos, color, radius, materialPath, slack, rigid );
				if ( cable is not null )
				{
					SetOwner( cable.EndPoint, cable.StartPoint );
					Track( cable.StartPoint, cable.EndPoint );
					wireInput.AttachRope = cable;
				}
			}
		}
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void DisconnectWireHost( GameObject inputGo, string inputName )
	{
		if ( !inputGo.IsValid() || !CanTarget( inputGo ) || string.IsNullOrEmpty( inputName ) ) return;
		var inComp = inputGo.GetComponent<WireNode>();
		if ( inComp.IsValid() ) inComp.DisconnectInput( inputName );
	}
}
