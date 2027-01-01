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

		var buttons = new Dictionary<string, Panel>();
		foreach ( var category in WireGateComponent.GetGates() )
		{
			var group = body.AddChild<Panel>( "sheet-group" );
			var header = group.AddChild<Panel>( "header" );
			var title = header.AddChild<Label>( "title" );
			title.Text = category.Key;

			var grid = group.AddChild<Panel>( "rows" );
			grid.Style.Set( "display: grid; grid-template-columns: repeat(2, 1fr); gap: 4px;" );

			foreach ( var gate in category.Value )
			{
				var gateName = gate;
				var btn = grid.AddChild<Panel>();
				buttons[gateName] = btn;
				var isActive = GateType == gateName;
				btn.SetClass( "selected", isActive );
				btn.Style.Set(
					"height: 30px; padding: 0 8px; border-radius: 4px; cursor: pointer; " +
					"align-items: center; justify-content: center; " +
					(isActive
						? "background-color: #3273eb; border: 1px solid #3273eb;"
						: "background-color: rgba(128, 128, 128, 0.14); border: 1px solid rgba(128, 128, 128, 0.24);")
				);

				var lbl = btn.AddChild<Label>();
				lbl.Text = gateName;
				lbl.Style.Set(
					"font-size: 12px; font-weight: 600; pointer-events: none; " +
					"text-overflow: ellipsis; white-space: nowrap; overflow: hidden; " +
					(isActive ? "color: #ffffff;" : "")
				);

				btn.AddEventListener( "onclick", e =>
				{
					GateType = gateName;
					foreach ( var kv in buttons )
					{
						var active = kv.Key == gateName;
						kv.Value.SetClass( "selected", active );
						kv.Value.Style.Set( active
							? "background-color: #3273eb; border: 1px solid #3273eb;"
							: "background-color: rgba(128, 128, 128, 0.14); border: 1px solid rgba(128, 128, 128, 0.24);" );
						var childLabel = kv.Value.Children.OfType<Label>().FirstOrDefault();
						if ( childLabel.IsValid() )
							childLabel.Style.Set( active ? "color: #ffffff;" : "color: inherit;" );
					}
					e.StopPropagation();
				} );
			}
		}
	}
}
