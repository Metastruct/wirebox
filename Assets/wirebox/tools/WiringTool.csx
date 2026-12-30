[Title( "Wiring" )]
[Icon( "cable" )]
[ClassName( "wire_wiring" )]
[Group( "Wirebox" )]
public sealed class WiringTool : ToolMode
{
	[Property, Sync, Title( "Wire Color" )]
	public Color WireColor { get; set; } = Color.Cyan;

	[Property, Sync, Range( 0.2f, 3f ), Step( 0.1f ), Title( "Wire Radius" )]
	public float WireRadius { get; set; } = 0.6f;

	private GameObject selectedInputEnt;
	private Vector3 selectedInputPos;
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

	protected override void OnStart()
	{
		base.OnStart();
		RegisterAction( ToolInput.Primary, () => PrimaryAction, OnPrimary );
		RegisterAction( ToolInput.Secondary, () => SecondaryAction, OnSecondary );
		RegisterAction( ToolInput.Reload, () => ReloadAction, OnReload );
	}

	public override void OnControl()
	{
		if ( Input.Pressed( "ToolMenu" ) )
		{
			Toolgun.SetToolMode( Input.Down( "run" ) ? "wire_debugger" : "wire_gate" );
			return;
		}
		var point = TraceSelect();
		UpdateHoveredPorts( point );
		DrawPortOverlay();
		base.OnControl();
	}

	protected override void OnDisabled()
	{
		ResetSelection();
		base.OnDisabled();
	}

	void ResetSelection()
	{
		selectedInputEnt = null;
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
			selectedInputPos = point.WorldPosition();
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

			ConnectWireHost( selectedInputEnt, selectedInputPos, outGo, point.WorldPosition(), outputName, selectedInputName, WireColor, WireRadius );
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
	public void ConnectWireHost( GameObject inputGo, Vector3 inputPos, GameObject outputGo, Vector3 outputPos, string outputName, string inputName, Color color, float radius )
	{
		if ( !inputGo.IsValid() || !outputGo.IsValid() ) return;
		if ( !CanTarget( inputGo ) || !CanTarget( outputGo ) ) return;
		var inComp = inputGo.GetComponent<WireNode>();
		var outComp = outputGo.GetComponent<WireNode>();
		if ( !inComp.IsValid() || !outComp.IsValid() ) return;
		if ( string.IsNullOrEmpty( inputName ) || string.IsNullOrEmpty( outputName ) ) return;
		if ( inComp.GetInput( inputName ) is null || outComp.GetOutput( outputName ) is null ) return;
		if ( !float.IsFinite( radius ) ) return;
		radius = Math.Clamp( radius, 0.2f, 3f );

		outComp.WireConnect( inputGo, outputName, inputName );

		var cable = WireCable.Create( inputGo, inputPos, outputGo, outputPos, color, radius );
		if ( cable is not null && inComp.inputs.TryGetValue( inputName, out var wireInput ) )
		{
			wireInput.AttachRope?.Destroy();
			wireInput.AttachRope = cable;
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
