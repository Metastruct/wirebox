using Sandbox.UI;

[Title( "Wire Gate" )]
[Icon( "memory" )]
[ClassName( "wire_gate" )]
[Group( "Wirebox" )]
public sealed class WireGateTool : ToolMode, ICustomSettingsSheet
{
	const string DefaultModel = "models/wirebox/katlatze/chip_rectangle.vmdl";
	private WireSpawner mount = new();
	public override bool UseSnapGrid => true;
	public override string MenuAction => "Return to Wiring";
	public override string ReloadAction => "Rotate 90°";

	[Property, Title( "Gate Type" )]
	public string GateType { get; set; } = "Add";

	[Property, Title( "Model" )]
	public string ModelPath { get; set; } = DefaultModel;

	protected override void OnStart()
	{
		base.OnStart();
		RegisterAction( ToolInput.Primary, () => $"Place Wire Gate ({GateType})", () => Place( false ) );
		RegisterAction( ToolInput.Secondary, () => $"Place Wire Gate Unwelded", () => Place( true ) );
	}

	public override void OnControl()
	{
		if ( Input.Pressed( "ToolMenu" ) )
		{
			Toolgun.SetToolMode( "wire_wiring" );
			return;
		}
		base.OnControl();
		mount.Preview( ModelPath, DefaultModel, TraceSelect() );
	}

	void Place( bool noWeld )
	{
		var point = TraceSelect();
		if ( !point.IsValid() ) return;
		SpawnHost( point, ModelPath, mount.Turns, noWeld, GateType, Input.Down( "run" ) );
		ShootEffects( point );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void SpawnHost( SelectionPoint point, string modelPath, int turns, bool noWeld, string gateType, bool forceNew )
	{
		var input = noWeld ? ToolInput.Secondary : ToolInput.Primary;
		if ( !CanTarget( point ) || !point.IsValid() ) return;
		if ( !WireGateComponent.GetGates().Values.Any( group => group.Contains( gateType ) ) ) return;

		if ( !forceNew && input == ToolInput.Primary )
		{
			var existing = point.GameObject.GetComponentInParent<WireGateComponent>( true );
			if ( existing.IsValid() && CanTarget( existing.GameObject ) && FireToolAction( input, updatingExisting: true ) )
			{
				existing.UpdateGate( gateType );
				existing.GameObject.Name = $"Wire Gate ({gateType})";
				existing.GameObject.Network.Refresh();
				FirePostToolAction( input );
				return;
			}
		}

		if ( !FireToolAction( input ) ) return;

		var title = $"Wire Gate ({gateType})";
		var go = WireSpawner.CreateProp( title, modelPath, DefaultModel, turns, point, noWeld );
		var gate = go.AddComponent<WireGateComponent>();
		gate.GateType = gateType;

		ApplyPhysicsProperties( go );
		SetOwner( go );
		go.NetworkSpawn( true, null );
		Track( go );
		AddUndoObject( go, title );
		CheckContraptionStats( point.GameObject );
		FirePostToolAction( input );
	}

	public void BuildSettingsSheet( Panel body )
	{
		WireSpawner.Settings( body, this, DefaultModel, ModelPath, path => ModelPath = path, "gate" );
		var container = body.AddChild<Panel>();
		container.Style.FlexDirection = FlexDirection.Column;
		container.Style.Padding = 4;

		foreach ( var category in WireGateComponent.GetGates() )
		{
			var header = container.AddChild<Label>();
			header.Text = category.Key;
			header.Style.FontSize = 13;
			header.Style.FontWeight = 700;
			header.Style.FontColor = Color.White.WithAlpha( 0.85f );
			header.Style.MarginTop = 6;
			header.Style.MarginBottom = 4;

			var row = container.AddChild<Panel>();
			row.Style.FlexDirection = FlexDirection.Row;
			row.Style.FlexWrap = Wrap.Wrap;

			foreach ( var gate in category.Value )
			{
				var gateName = gate;
				var btn = row.AddChild<Panel>();
				btn.Style.PaddingLeft = 8;
				btn.Style.PaddingRight = 8;
				btn.Style.PaddingTop = 4;
				btn.Style.PaddingBottom = 4;
				btn.Style.MarginRight = 4;
				btn.Style.MarginBottom = 4;
				btn.Style.BorderTopLeftRadius = 4;
				btn.Style.BorderTopRightRadius = 4;
				btn.Style.BorderBottomLeftRadius = 4;
				btn.Style.BorderBottomRightRadius = 4;
				btn.Style.BackgroundColor = GateType == gateName ? Color.Cyan.WithAlpha( 0.35f ) : Color.White.WithAlpha( 0.08f );

				var lbl = btn.AddChild<Label>();
				lbl.Text = gateName;
				lbl.Style.FontSize = 12;
				lbl.Style.FontColor = Color.White;

				btn.AddEventListener( "onclick", e =>
				{
					GateType = gateName;
					e.StopPropagation();
				} );
			}
		}
	}
}
