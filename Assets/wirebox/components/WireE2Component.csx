[Title( "Expression 2" )]
[ClassName( "ent_wire_expression2" )]
public sealed class WireE2Component : Component
{
	[Sync( SyncFlags.FromHost ), Property] public string ChipName { get; set; } = "generic";
	[Sync( SyncFlags.FromHost ), Property] public string SourceCode { get; set; } = "";
	[Sync( SyncFlags.FromHost )] public string StatusText { get; set; } = "Ready";
	[Sync( SyncFlags.FromHost )] public bool HasError { get; set; } = false;
	[Sync( SyncFlags.FromHost )] public int LastOps { get; set; } = 0;

	private WireNode wire;
	private E2Context ctx;
	private string compiledSource;
	private float nextIntervalTime;
	private bool pendingInputTrigger;
	private bool? lastErrorVisual;

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.OverlayProvider = () => HasError
			? $"E2: {ChipName} [ERROR]\n{StatusText}"
			: $"E2: {ChipName} ({LastOps} ops)\n{StatusText}";

		if ( !string.IsNullOrEmpty( SourceCode ) )
			Upload( SourceCode, isFirst: true );
	}

	public string Upload( string source, bool isFirst = true )
	{
		source ??= "";
		if ( !IsProxy ) SourceCode = source;
		compiledSource = source;

		ctx?.Cleanup();
		ctx = null;

		wire ??= GameObject.GetOrAddComponent<WireNode>();

		E2Program prog;
		try
		{
			prog = E2Parser.Parse( source );
		}
		catch ( Exception ex )
		{
			SetErrorState( ex.Message );
			return ex.Message;
		}

		if ( !IsProxy )
		{
			ChipName = prog.Header.Name;
			GameObject.Name = $"E2 ({ChipName})";
		}

		ctx = new E2Context( this, prog );
		RebuildWirePorts( prog.Header );

		if ( Networking.IsHost )
		{
			ClearErrorState();
			RunChip( isFirst: isFirst, clkName: "" );
		}

		return null;
	}

	private void RebuildWirePorts( E2Header header )
	{
		var keepInputs = new HashSet<string>( header.Inputs.Select( x => x.Name ), StringComparer.Ordinal );
		foreach ( var oldIn in wire.inputs.Keys.ToArray() )
		{
			if ( !keepInputs.Contains( oldIn ) )
			{
				wire.DisconnectInputLocal( oldIn, true );
				wire.inputs.Remove( oldIn );
				wire.inputHandlers.Remove( oldIn );
			}
		}

		foreach ( var inp in header.Inputs )
		{
			var name = inp.Name;
			var type = inp.Type;
			wire.RegisterInputAny( name, raw => OnWireInput( name, type, raw ), E2Val.Default( type ).ToWireObject() );
			if ( wire.inputs.TryGetValue( name, out var wi ) )
				wi.type = E2Val.ToWirePortType( type );
		}

		var keepOutputs = new HashSet<string>( header.Outputs.Select( x => x.Name ), StringComparer.Ordinal );
		foreach ( var oldOut in wire.outputs.Keys.ToArray() )
		{
			if ( !keepOutputs.Contains( oldOut ) )
			{
				var output = wire.outputs[oldOut];
				foreach ( var connectedIn in output.connected.ToArray() )
				{
					if ( connectedIn.entity.IsValid() )
						connectedIn.entity.GetComponent<WireNode>()?.DisconnectInputLocal( connectedIn.inputName );
				}
				wire.outputs.Remove( oldOut );
			}
		}

		foreach ( var outp in header.Outputs )
			wire.RegisterOutput( outp.Name, E2Val.ToWirePortType( outp.Type ) );
	}

	private void OnWireInput( string name, E2Type type, object raw )
	{
		if ( ctx is null || !Networking.IsHost ) return;
		var val = E2Val.FromWireObject( raw, type );
		if ( ctx.Globals.TryGetValue( name, out var oldVal ) )
			ctx.PrevInputs[name] = oldVal;
		ctx.Globals[name] = val;
		ctx.TriggeredInputs.Add( name );

		var h = ctx.Program.Header;
		if ( !h.TriggerNone && (h.TriggerAll || h.Triggers.Contains( name )) )
			pendingInputTrigger = true;
	}

	private void SyncConnectedInputs()
	{
		if ( ctx is null || !wire.IsValid() ) return;
		ctx.ConnectedInputs.Clear();
		foreach ( var kv in wire.inputs )
			if ( kv.Value.IsDriven() ) ctx.ConnectedInputs.Add( kv.Key );
	}

	private void PushOutputs()
	{
		if ( ctx is null || !wire.IsValid() ) return;
		foreach ( var outp in ctx.Program.Header.Outputs )
		{
			if ( ctx.Globals.TryGetValue( outp.Name, out var val ) )
			{
				var coerced = val.ConvertTo( outp.Type );
				wire.TriggerOutput( outp.Name, coerced.ToWireObject() );
			}
		}
	}

	private void RunChip( bool isFirst, string clkName )
	{
		if ( ctx is null || HasError || !Networking.IsHost ) return;

		SyncConnectedInputs();
		try
		{
			ctx.Execute( isFirst, clkName );
			LastOps = ctx.Ops;
			PushOutputs();
			ctx.TriggeredInputs.Clear();

			if ( ctx.IntervalMs > 0f && (isFirst || clkName == "interval" || nextIntervalTime <= 0f) )
				nextIntervalTime = Time.Now + MathF.Max( 0.01f, ctx.IntervalMs / 1000f );

			if ( ctx.PrintLog.Count > 0 )
				StatusText = ctx.PrintLog[ctx.PrintLog.Count - 1];
			else
				StatusText = "Running";

			if ( ctx.SelfDestructRequested )
			{
				GameObject.Destroy();
				return;
			}
			if ( ctx.ResetRequested )
			{
				Upload( SourceCode, isFirst: true );
				return;
			}
		}
		catch ( Exception ex )
		{
			SetErrorState( ex.Message );
		}
	}

	private void SetErrorState( string msg )
	{
		if ( !IsProxy )
		{
			HasError = true;
			StatusText = msg;
		}
		UpdateErrorVisual();
	}

	private void ClearErrorState()
	{
		if ( !IsProxy )
		{
			HasError = false;
			StatusText = "Running";
		}
		UpdateErrorVisual();
	}

	private void UpdateErrorVisual()
	{
		if ( lastErrorVisual == HasError ) return;
		lastErrorVisual = HasError;
		var mr = GetComponent<ModelRenderer>();
		if ( mr.IsValid() )
			mr.Tint = HasError ? new Color( 1f, 0.25f, 0.25f ) : Color.White;
	}

	protected override void OnUpdate()
	{
		// Re-parse on clients if SourceCode synced after OnEnabled (so ports exist for WiringTool)
		if ( IsProxy && !string.IsNullOrEmpty( SourceCode ) && compiledSource != SourceCode )
			Upload( SourceCode, isFirst: false );

		UpdateErrorVisual();

		if ( !Networking.IsHost || ctx is null || HasError ) return;

		if ( pendingInputTrigger )
		{
			pendingInputTrigger = false;
			RunChip( isFirst: false, clkName: "" );
			if ( ctx is null || HasError ) return;
		}

		if ( ctx.RunOnTick )
		{
			RunChip( isFirst: false, clkName: "tick" );
			if ( ctx is null || HasError ) return;
		}

		if ( ctx.IntervalMs > 0f && Time.Now >= nextIntervalTime )
		{
			nextIntervalTime = Time.Now + MathF.Max( 0.01f, ctx.IntervalMs / 1000f );
			RunChip( isFirst: false, clkName: "interval" );
			if ( ctx is null || HasError ) return;
		}

		if ( ctx.Timers.Count > 0 )
		{
			var fired = ctx.Timers.Where( kv => Time.Now >= kv.Value ).Select( kv => kv.Key ).ToArray();
			foreach ( var tn in fired )
			{
				ctx.Timers.Remove( tn );
				RunChip( isFirst: false, clkName: tn );
				if ( ctx is null || HasError ) return;
			}
		}
	}

	protected override void OnDisabled()
	{
		ctx?.Cleanup();
	}

	protected override void OnDestroy()
	{
		ctx?.Cleanup();
		ctx = null;
		base.OnDestroy();
	}
}
