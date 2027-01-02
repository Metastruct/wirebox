/// <summary>
/// Expression 2 runtime evaluator + 1:1 GMod Wiremod standard library
/// (Core, Math/Trig, Vectors/Angles, Strings, Arrays/Tables, Entities/Physics,
/// Ranger, Holograms, Sounds, and Wirelink) with tick/ops quota protection.
/// </summary>
public sealed class E2Context
{
	public WireE2Component Chip;
	public E2Program Program;
	public Dictionary<string, E2Val> Globals = new( StringComparer.Ordinal );
	public Dictionary<string, E2Val> PrevInputs = new( StringComparer.Ordinal );
	public HashSet<string> TriggeredInputs = new( StringComparer.Ordinal );
	public HashSet<string> ConnectedInputs = new( StringComparer.Ordinal );
	public List<Dictionary<string, E2Val>> LocalScopes = new();

	// Execution state
	public bool IsFirst;
	public bool IsDuped;
	public string ClkName = "";
	public int Ops;
	public int MaxQuota = 25000;
	public bool RunOnTick;
	public float IntervalMs;
	public Dictionary<string, float> Timers = new( StringComparer.Ordinal );
	public bool ExitRequested;
	public bool ResetRequested;
	public bool SelfDestructRequested;

	// Ranger state (1:1 GMod rangerPersist/Filter/HitWater/HitEntities)
	public bool RangerPersist;
	public bool RangerHitWater;
	public bool RangerHitEntities = true;
	public bool RangerDefaultZero = true;
	public List<GameObject> RangerFilter = new();

	// Holograms owned by this chip (cleaned up on reset/destroy)
	public Dictionary<int, GameObject> Holos = new();
	public const int MaxHolos = 64;

	// Active sounds owned by this chip
	public Dictionary<string, SoundHandle> Sounds = new( StringComparer.OrdinalIgnoreCase );

	// Print buffer (last few messages for overlay/log)
	public List<string> PrintLog = new();

	// Control flow signals
	private bool sigBreak;
	private bool sigContinue;
	private bool sigReturn;
	private E2Val returnVal;
	private int callDepth;

	public E2Context( WireE2Component chip, E2Program program )
	{
		Chip = chip;
		Program = program;
		foreach ( var inp in program.Header.Inputs )
		{
			var def = E2Val.Default( inp.Type );
			Globals[inp.Name] = def;
			PrevInputs[inp.Name] = def;
		}
		foreach ( var outp in program.Header.Outputs )
			Globals[outp.Name] = E2Val.Default( outp.Type );
		foreach ( var per in program.Header.Persists )
			Globals[per.Name] = E2Val.Default( per.Type );
	}

	public void Cleanup()
	{
		foreach ( var h in Holos.Values )
			if ( h.IsValid() ) h.Destroy();
		Holos.Clear();
		foreach ( var s in Sounds.Values )
			if ( s.IsValid() ) s.Stop();
		Sounds.Clear();
	}

	private void Charge( int cost = 1 )
	{
		Ops += cost;
		if ( Ops > MaxQuota )
			throw new Exception( $"Tick quota exceeded ({Ops}/{MaxQuota} ops)" );
	}

	public void Execute( bool isFirst, string clkName )
	{
		IsFirst = isFirst;
		ClkName = clkName ?? "";
		Ops = 0;
		ExitRequested = false;
		ResetRequested = false;
		SelfDestructRequested = false;
		sigBreak = sigContinue = sigReturn = false;
		callDepth = 0;
		LocalScopes.Clear();

		ExecBlock( Program.Statements );

		if ( !RangerPersist ) ResetRangerState();
	}

	private void ResetRangerState()
	{
		RangerHitWater = false;
		RangerHitEntities = true;
		RangerDefaultZero = true;
		RangerFilter.Clear();
	}

	private E2Val GetVar( string name )
	{
		for ( int i = LocalScopes.Count - 1; i >= 0; i-- )
			if ( LocalScopes[i].TryGetValue( name, out var lv ) ) return lv;
		if ( Globals.TryGetValue( name, out var gv ) ) return gv;
		return E2Val.Zero;
	}

	private void SetVar( string name, E2Val val, bool forceLocal = false )
	{
		val ??= E2Val.Zero;
		if ( forceLocal && LocalScopes.Count > 0 )
		{
			LocalScopes[LocalScopes.Count - 1][name] = val;
			return;
		}
		for ( int i = LocalScopes.Count - 1; i >= 0; i-- )
		{
			if ( LocalScopes[i].ContainsKey( name ) )
			{
				LocalScopes[i][name] = val;
				return;
			}
		}
		Globals[name] = val;
	}

	private void ExecBlock( List<E2Stmt> stmts )
	{
		foreach ( var s in stmts )
		{
			ExecStmt( s );
			if ( ExitRequested || ResetRequested || SelfDestructRequested || sigBreak || sigContinue || sigReturn )
				return;
		}
	}

	private void ExecStmt( E2Stmt s )
	{
		Charge( 1 );
		switch ( s.Kind )
		{
			case "funcdef":
				return;
			case "expr":
				Eval( s.Expr );
				return;
			case "break":
				sigBreak = true;
				return;
			case "continue":
				sigContinue = true;
				return;
			case "return":
				returnVal = s.Expr is not null ? Eval( s.Expr ) : E2Val.VoidVal;
				sigReturn = true;
				return;
			case "if":
				if ( Eval( s.Cond ).AsBool() )
				{
					ExecBlock( s.Body );
					return;
				}
				if ( s.ElseIfs is not null )
				{
					foreach ( var ei in s.ElseIfs )
					{
						if ( Eval( ei.Cond ).AsBool() )
						{
							ExecBlock( ei.Body );
							return;
						}
					}
				}
				if ( s.ElseBody is not null )
					ExecBlock( s.ElseBody );
				return;
			case "while":
				while ( Eval( s.Cond ).AsBool() )
				{
					Charge( 2 );
					ExecBlock( s.Body );
					if ( sigBreak ) { sigBreak = false; break; }
					if ( sigContinue ) { sigContinue = false; continue; }
					if ( sigReturn || ExitRequested || ResetRequested || SelfDestructRequested ) break;
				}
				return;
			case "for":
				{
					double start = Eval( s.Start ).AsNumber();
					double end = Eval( s.End ).AsNumber();
					double step = s.Step is not null ? Eval( s.Step ).AsNumber() : (end >= start ? 1 : -1);
					if ( step == 0 ) return;
					for ( double cur = start; step > 0 ? cur <= end : cur >= end; cur += step )
					{
						Charge( 2 );
						SetVar( s.VarName, E2Val.FromNumber( cur ) );
						ExecBlock( s.Body );
						if ( sigBreak ) { sigBreak = false; break; }
						if ( sigContinue ) { sigContinue = false; continue; }
						if ( sigReturn || ExitRequested || ResetRequested || SelfDestructRequested ) break;
					}
					return;
				}
			case "foreach":
				{
					var target = Eval( s.Expr );
					if ( target.Type == E2Type.Array && target.Arr is not null )
					{
						for ( int i = 0; i < target.Arr.Items.Count; i++ )
						{
							Charge( 2 );
							SetVar( s.VarName, E2Val.FromNumber( i + 1 ) );
							SetVar( s.ValName, target.Arr.Items[i].ConvertTo( s.ValType ) );
							ExecBlock( s.Body );
							if ( sigBreak ) { sigBreak = false; break; }
							if ( sigContinue ) { sigContinue = false; continue; }
							if ( sigReturn || ExitRequested || ResetRequested || SelfDestructRequested ) break;
						}
					}
					else if ( target.Type == E2Type.Table && target.Tbl is not null )
					{
						foreach ( var kv in target.Tbl.Map.ToArray() )
						{
							Charge( 2 );
							SetVar( s.VarName, double.TryParse( kv.Key, out var nk ) ? E2Val.FromNumber( nk ) : E2Val.FromString( kv.Key ) );
							SetVar( s.ValName, kv.Value.ConvertTo( s.ValType ) );
							ExecBlock( s.Body );
							if ( sigBreak ) { sigBreak = false; break; }
							if ( sigContinue ) { sigContinue = false; continue; }
							if ( sigReturn || ExitRequested || ResetRequested || SelfDestructRequested ) break;
						}
					}
					return;
				}
			case "switch":
				{
					var val = Eval( s.Expr );
					bool matched = false;
					if ( s.Cases is not null )
					{
						foreach ( var c in s.Cases )
						{
							if ( matched || val.EqualsVal( Eval( c.Cond ) ) )
							{
								matched = true;
								ExecBlock( c.Body );
								if ( sigBreak ) { sigBreak = false; return; }
								if ( sigReturn || ExitRequested || ResetRequested || SelfDestructRequested ) return;
							}
						}
					}
					if ( !matched && s.ElseBody is not null )
					{
						ExecBlock( s.ElseBody );
						if ( sigBreak ) sigBreak = false;
					}
					return;
				}
		}
	}

	private E2Val Eval( E2Expr e )
	{
		if ( e is null ) return E2Val.Zero;
		Charge( 1 );

		switch ( e.Kind )
		{
			case "num": return E2Val.FromNumber( e.Num );
			case "str": return E2Val.FromString( e.Str );
			case "var": return GetVar( e.Str );
			case "unary": return EvalUnary( e );
			case "binary": return EvalBinary( e );
			case "ternary": return Eval( e.Left ).AsBool() ? Eval( e.Right ) : Eval( e.Third );
			case "assign": return EvalAssign( e );
			case "postinc": return EvalPostInc( e );
			case "index": return EvalIndex( e );
			case "call": return EvalCall( e.Str, null, e.Args );
			case "method": return EvalCall( e.Str, Eval( e.Left ), e.Args );
		}
		return E2Val.Zero;
	}

	private E2Val EvalUnary( E2Expr e )
	{
		if ( e.Op == "~" && e.Left.Kind == "var" )
			return E2Val.FromBool( TriggeredInputs.Contains( e.Left.Str ) );
		if ( e.Op == "->" && e.Left.Kind == "var" )
			return E2Val.FromBool( ConnectedInputs.Contains( e.Left.Str ) );
		if ( e.Op == "$" && e.Left.Kind == "var" )
		{
			var cur = GetVar( e.Left.Str );
			var prev = PrevInputs.TryGetValue( e.Left.Str, out var pv ) ? pv : E2Val.Default( cur.Type );
			if ( cur.Type == E2Type.Vector ) return E2Val.FromVector( cur.Vec - prev.AsVector() );
			if ( cur.Type == E2Type.Angle ) return E2Val.FromAngle( cur.Ang - prev.AsAngle() );
			return E2Val.FromNumber( cur.AsNumber() - prev.AsNumber() );
		}

		var v = Eval( e.Left );
		return e.Op switch
		{
			"-" => v.Type == E2Type.Vector ? E2Val.FromVector( -v.Vec )
				: v.Type == E2Type.Vector2 ? E2Val.FromVector2( -v.Vec2 )
				: v.Type == E2Type.Angle ? E2Val.FromAngle( new Angles( -v.Ang.pitch, -v.Ang.yaw, -v.Ang.roll ) )
				: E2Val.FromNumber( -v.AsNumber() ),
			"!" => E2Val.FromBool( !v.AsBool() ),
			"~" => E2Val.FromNumber( ~(long)v.AsNumber() ),
			_ => v,
		};
	}

	private E2Val EvalBinary( E2Expr e )
	{
		if ( e.Op == "&" ) return E2Val.FromBool( Eval( e.Left ).AsBool() && Eval( e.Right ).AsBool() );
		if ( e.Op == "|" ) return E2Val.FromBool( Eval( e.Left ).AsBool() || Eval( e.Right ).AsBool() );
		if ( e.Op == "?:" ) { var lv = Eval( e.Left ); return lv.AsBool() ? lv : Eval( e.Right ); }

		var a = Eval( e.Left );
		var b = Eval( e.Right );

		if ( e.Op == "==" ) return E2Val.FromBool( a.EqualsVal( b ) );
		if ( e.Op == "!=" ) return E2Val.FromBool( !a.EqualsVal( b ) );
		if ( e.Op == "<" ) return E2Val.FromBool( a.AsNumber() < b.AsNumber() );
		if ( e.Op == "<=" ) return E2Val.FromBool( a.AsNumber() <= b.AsNumber() );
		if ( e.Op == ">" ) return E2Val.FromBool( a.AsNumber() > b.AsNumber() );
		if ( e.Op == ">=" ) return E2Val.FromBool( a.AsNumber() >= b.AsNumber() );

		if ( e.Op == "+" )
		{
			if ( a.Type == E2Type.String || b.Type == E2Type.String ) return E2Val.FromString( a.AsString() + b.AsString() );
			if ( a.Type == E2Type.Vector || b.Type == E2Type.Vector ) return E2Val.FromVector( a.AsVector() + b.AsVector() );
			if ( a.Type == E2Type.Vector2 && b.Type == E2Type.Vector2 ) return E2Val.FromVector2( a.Vec2 + b.Vec2 );
			if ( a.Type == E2Type.Angle || b.Type == E2Type.Angle ) return E2Val.FromAngle( a.AsAngle() + b.AsAngle() );
			return E2Val.FromNumber( a.AsNumber() + b.AsNumber() );
		}
		if ( e.Op == "-" )
		{
			if ( a.Type == E2Type.Vector || b.Type == E2Type.Vector ) return E2Val.FromVector( a.AsVector() - b.AsVector() );
			if ( a.Type == E2Type.Vector2 && b.Type == E2Type.Vector2 ) return E2Val.FromVector2( a.Vec2 - b.Vec2 );
			if ( a.Type == E2Type.Angle || b.Type == E2Type.Angle ) return E2Val.FromAngle( a.AsAngle() - b.AsAngle() );
			return E2Val.FromNumber( a.AsNumber() - b.AsNumber() );
		}
		if ( e.Op == "*" )
		{
			if ( a.Type == E2Type.Vector && b.Type == E2Type.Number ) return E2Val.FromVector( a.Vec * (float)b.Num );
			if ( a.Type == E2Type.Number && b.Type == E2Type.Vector ) return E2Val.FromVector( b.Vec * (float)a.Num );
			if ( a.Type == E2Type.Vector && b.Type == E2Type.Vector ) return E2Val.FromVector( a.Vec * b.Vec );
			if ( a.Type == E2Type.Vector2 && b.Type == E2Type.Number ) return E2Val.FromVector2( a.Vec2 * (float)b.Num );
			if ( a.Type == E2Type.Angle && b.Type == E2Type.Number ) return E2Val.FromAngle( a.Ang * (float)b.Num );
			if ( a.Type == E2Type.Number && b.Type == E2Type.Angle ) return E2Val.FromAngle( b.Ang * (float)a.Num );
			return E2Val.FromNumber( a.AsNumber() * b.AsNumber() );
		}
		if ( e.Op == "/" )
		{
			if ( a.Type == E2Type.Vector && b.Type == E2Type.Number ) return b.Num == 0 ? E2Val.FromVector( Vector3.Zero ) : E2Val.FromVector( a.Vec / (float)b.Num );
			if ( a.Type == E2Type.Angle && b.Type == E2Type.Number ) return b.Num == 0 ? E2Val.FromAngle( Angles.Zero ) : E2Val.FromAngle( a.Ang * (1f / (float)b.Num) );
			var bn = b.AsNumber();
			return bn == 0 ? E2Val.Zero : E2Val.FromNumber( a.AsNumber() / bn );
		}
		if ( e.Op == "%" )
		{
			var bn = b.AsNumber();
			return bn == 0 ? E2Val.Zero : E2Val.FromNumber( a.AsNumber() % bn );
		}
		if ( e.Op == "^" ) return E2Val.FromNumber( Math.Pow( a.AsNumber(), b.AsNumber() ) );
		if ( e.Op == "&&" ) return E2Val.FromNumber( (long)a.AsNumber() & (long)b.AsNumber() );
		if ( e.Op == "||" ) return E2Val.FromNumber( (long)a.AsNumber() | (long)b.AsNumber() );
		if ( e.Op == "^^" ) return E2Val.FromNumber( (long)a.AsNumber() ^ (long)b.AsNumber() );
		if ( e.Op == "<<" ) return E2Val.FromNumber( (long)a.AsNumber() << (int)b.AsNumber() );
		if ( e.Op == ">>" ) return E2Val.FromNumber( (long)a.AsNumber() >> (int)b.AsNumber() );
		return E2Val.Zero;
	}

	private E2Val EvalAssign( E2Expr e )
	{
		var rhs = Eval( e.Right );
		if ( e.Op != "=" )
		{
			var cur = Eval( e.Left );
			var binOp = e.Op.Substring( 0, 1 );
			rhs = ApplyCompound( cur, binOp, rhs );
		}

		if ( e.Left.Kind == "var" )
		{
			SetVar( e.Left.Str, rhs, e.IsLocal );
			return rhs;
		}
		if ( e.Left.Kind == "index" )
		{
			var target = Eval( e.Left.Left );
			var idx = Eval( e.Left.Right );
			var val = e.Left.IndexType != E2Type.Void ? rhs.ConvertTo( e.Left.IndexType ) : rhs;
			if ( target.Type == E2Type.Array && target.Arr is not null )
				target.Arr.Set( (int)idx.AsNumber(), val );
			else if ( target.Type == E2Type.Table && target.Tbl is not null )
				target.Tbl.Set( E2Table.KeyOf( idx ), val );
			else if ( target.Type == E2Type.Wirelink && target.WL is not null )
				target.WL.Write( idx.AsString(), val );
			return val;
		}
		return rhs;
	}

	private E2Val ApplyCompound( E2Val a, string op, E2Val b )
	{
		return op switch
		{
			"+" => a.Type == E2Type.String || b.Type == E2Type.String ? E2Val.FromString( a.AsString() + b.AsString() )
				: a.Type == E2Type.Vector ? E2Val.FromVector( a.Vec + b.AsVector() )
				: a.Type == E2Type.Angle ? E2Val.FromAngle( a.Ang + b.AsAngle() )
				: E2Val.FromNumber( a.AsNumber() + b.AsNumber() ),
			"-" => a.Type == E2Type.Vector ? E2Val.FromVector( a.Vec - b.AsVector() )
				: a.Type == E2Type.Angle ? E2Val.FromAngle( a.Ang - b.AsAngle() )
				: E2Val.FromNumber( a.AsNumber() - b.AsNumber() ),
			"*" => a.Type == E2Type.Vector ? E2Val.FromVector( a.Vec * (float)b.AsNumber() )
				: E2Val.FromNumber( a.AsNumber() * b.AsNumber() ),
			"/" => b.AsNumber() == 0 ? E2Val.Zero : E2Val.FromNumber( a.AsNumber() / b.AsNumber() ),
			"%" => b.AsNumber() == 0 ? E2Val.Zero : E2Val.FromNumber( a.AsNumber() % b.AsNumber() ),
			_ => b,
		};
	}

	private E2Val EvalPostInc( E2Expr e )
	{
		var cur = Eval( e.Left );
		var next = E2Val.FromNumber( cur.AsNumber() + (e.Op == "++" ? 1 : -1) );
		if ( e.Left.Kind == "var" ) SetVar( e.Left.Str, next );
		return cur;
	}

	private E2Val EvalIndex( E2Expr e )
	{
		var target = Eval( e.Left );
		var idx = Eval( e.Right );
		if ( target.Type == E2Type.Array && target.Arr is not null )
			return target.Arr.Get( (int)idx.AsNumber(), e.IndexType );
		if ( target.Type == E2Type.Table && target.Tbl is not null )
			return target.Tbl.Get( E2Table.KeyOf( idx ), e.IndexType );
		if ( target.Type == E2Type.Wirelink && target.WL is not null )
			return target.WL.Read( idx.AsString(), e.IndexType == E2Type.Void ? E2Type.Number : e.IndexType );
		if ( target.Type == E2Type.String )
		{
			int i = (int)idx.AsNumber() - 1;
			var s = target.Str ?? "";
			return i >= 0 && i < s.Length ? E2Val.FromString( s[i].ToString() ) : E2Val.EmptyString;
		}
		if ( target.Type == E2Type.Vector )
		{
			int i = (int)idx.AsNumber();
			return E2Val.FromNumber( i == 1 ? target.Vec.x : i == 2 ? target.Vec.y : i == 3 ? target.Vec.z : 0 );
		}
		if ( target.Type == E2Type.Angle )
		{
			int i = (int)idx.AsNumber();
			return E2Val.FromNumber( i == 1 ? target.Ang.pitch : i == 2 ? target.Ang.yaw : i == 3 ? target.Ang.roll : 0 );
		}
		return E2Val.Zero;
	}

	private E2Val EvalCall( string name, E2Val self, List<E2Expr> argExprs )
	{
		Charge( 2 );
		var args = new List<E2Val>( argExprs.Count );
		foreach ( var ae in argExprs ) args.Add( Eval( ae ) );

		// User-defined E2 functions
		if ( Program.Functions.TryGetValue( name, out var ufn ) )
			return InvokeUserFunc( ufn, self, args );

		if ( self is not null )
			return CallMethod( self, name, args );

		return CallFree( name, args );
	}

	private E2Val InvokeUserFunc( E2FuncDef fn, E2Val self, List<E2Val> args )
	{
		if ( callDepth >= 32 ) throw new Exception( "Stack overflow (recursion limit 32)" );
		callDepth++;
		var scope = new Dictionary<string, E2Val>( StringComparer.Ordinal );
		if ( self is not null ) scope["This"] = self;
		for ( int i = 0; i < fn.Params.Count; i++ )
		{
			var v = i < args.Count ? args[i] : E2Val.Default( fn.Params[i].Type );
			scope[fn.Params[i].Name] = v.ConvertTo( fn.Params[i].Type );
		}
		LocalScopes.Add( scope );
		var prevRet = sigReturn;
		var prevVal = returnVal;
		sigReturn = false;
		returnVal = E2Val.Default( fn.ReturnType );
		try
		{
			ExecBlock( fn.Body );
			var result = returnVal ?? E2Val.Default( fn.ReturnType );
			return fn.ReturnType != E2Type.Void ? result.ConvertTo( fn.ReturnType ) : result;
		}
		finally
		{
			LocalScopes.RemoveAt( LocalScopes.Count - 1 );
			sigReturn = prevRet;
			returnVal = prevVal;
			callDepth--;
		}
	}

	private double ArgN( List<E2Val> a, int i, double def = 0 ) => i < a.Count ? a[i].AsNumber() : def;
	private string ArgS( List<E2Val> a, int i, string def = "" ) => i < a.Count ? a[i].AsString() : def;
	private Vector3 ArgV( List<E2Val> a, int i ) => i < a.Count ? a[i].AsVector() : Vector3.Zero;
	private Angles ArgA( List<E2Val> a, int i ) => i < a.Count ? a[i].AsAngle() : Angles.Zero;
	private GameObject ArgE( List<E2Val> a, int i ) => i < a.Count ? a[i].AsEntity() : null;

	private E2Val CallFree( string name, List<E2Val> a )
	{
		const double D2R = Math.PI / 180.0;
		const double R2D = 180.0 / Math.PI;

		switch ( name )
		{
			// Core & execution
			case "first": return E2Val.FromBool( IsFirst );
			case "duped": return E2Val.FromBool( IsDuped );
			case "clk":
				if ( a.Count == 0 ) return E2Val.FromBool( ClkName == "interval" );
				return E2Val.FromBool( string.Equals( ClkName, ArgS( a, 0 ), StringComparison.Ordinal ) );
			case "clkName": return E2Val.FromString( ClkName );
			case "interval": IntervalMs = MathF.Max( 0f, (float)ArgN( a, 0 ) ); return E2Val.VoidVal;
			case "runOnTick": RunOnTick = ArgN( a, 0 ) != 0; return E2Val.VoidVal;
			case "timer":
				{
					var tn = ArgS( a, 0 );
					var ms = (float)ArgN( a, 1 );
					if ( !string.IsNullOrEmpty( tn ) ) Timers[tn] = Time.Now + MathF.Max( 0.01f, ms / 1000f );
					return E2Val.VoidVal;
				}
			case "stoptimer": Timers.Remove( ArgS( a, 0 ) ); return E2Val.VoidVal;
			case "ops": return E2Val.FromNumber( Ops );
			case "maxquota": return E2Val.FromNumber( MaxQuota );
			case "perf":
				{
					double pct = a.Count > 0 ? ArgN( a, 0 ) : 100.0;
					return E2Val.FromBool( Ops < MaxQuota * (pct / 100.0) );
				}
			case "curtime": case "realtime": case "systime": return E2Val.FromNumber( Time.Now );
			case "exit": ExitRequested = true; return E2Val.VoidVal;
			case "reset": ResetRequested = true; return E2Val.VoidVal;
			case "selfDestruct": case "selfDestructAll": SelfDestructRequested = true; return E2Val.VoidVal;
			case "setName": if ( Chip.IsValid() ) Chip.ChipName = ArgS( a, 0, "generic" ); return E2Val.VoidVal;
			case "noDuplications": return E2Val.VoidVal;
			case "print": case "hint":
				{
					var msg = string.Join( " ", a.Select( x => x.AsString() ) );
					PrintLog.Add( msg );
					if ( PrintLog.Count > 8 ) PrintLog.RemoveAt( 0 );
					Log.Info( $"[E2:{Chip?.ChipName ?? "generic"}] {msg}" );
					return E2Val.VoidVal;
				}

			// Entities & players
			case "entity": return E2Val.FromEntity( Chip.IsValid() ? Chip.GameObject : null );
			case "owner": return E2Val.FromEntity( FindOwnerPlayer() );
			case "world": return E2Val.FromEntity( null );
			case "players":
				{
					var arr = new E2Array();
					if ( Chip.IsValid() && Chip.Scene.IsValid() )
						foreach ( var p in Chip.Scene.GetAllComponents<Player>() )
							if ( p.IsValid() ) arr.Push( E2Val.FromEntity( p.GameObject ) );
					return E2Val.FromArray( arr );
				}
			case "numPlayers":
				return E2Val.FromNumber( Chip.IsValid() && Chip.Scene.IsValid() ? Chip.Scene.GetAllComponents<Player>().Count() : 0 );
			case "findPlayerByName":
				{
					var needle = ArgS( a, 0 );
					if ( Chip.IsValid() && Chip.Scene.IsValid() && !string.IsNullOrEmpty( needle ) )
					{
						var p = Chip.Scene.GetAllComponents<Player>()
							.FirstOrDefault( x => x.IsValid() && (x.Network.Owner?.DisplayName?.Contains( needle, StringComparison.OrdinalIgnoreCase ) == true || x.GameObject.Name.Contains( needle, StringComparison.OrdinalIgnoreCase )) );
						if ( p.IsValid() ) return E2Val.FromEntity( p.GameObject );
					}
					return E2Val.FromEntity( null );
				}

			// Math & Trig (1:1 GMod: sin/cos/tan take DEGREES, sinr/cosr/tanr take RADIANS!)
			case "pi": return E2Val.FromNumber( Math.PI );
			case "e": return E2Val.FromNumber( Math.E );
			case "phi": return E2Val.FromNumber( 1.618033988749895 );
			case "abs": return E2Val.FromNumber( Math.Abs( ArgN( a, 0 ) ) );
			case "sin": return E2Val.FromNumber( Math.Sin( ArgN( a, 0 ) * D2R ) );
			case "cos": return E2Val.FromNumber( Math.Cos( ArgN( a, 0 ) * D2R ) );
			case "tan": return E2Val.FromNumber( Math.Tan( ArgN( a, 0 ) * D2R ) );
			case "asin": return E2Val.FromNumber( Math.Asin( Math.Clamp( ArgN( a, 0 ), -1, 1 ) ) * R2D );
			case "acos": return E2Val.FromNumber( Math.Acos( Math.Clamp( ArgN( a, 0 ), -1, 1 ) ) * R2D );
			case "atan": return E2Val.FromNumber( a.Count >= 2 ? Math.Atan2( ArgN( a, 0 ), ArgN( a, 1 ) ) * R2D : Math.Atan( ArgN( a, 0 ) ) * R2D );
			case "sinr": return E2Val.FromNumber( Math.Sin( ArgN( a, 0 ) ) );
			case "cosr": return E2Val.FromNumber( Math.Cos( ArgN( a, 0 ) ) );
			case "tanr": return E2Val.FromNumber( Math.Tan( ArgN( a, 0 ) ) );
			case "asinr": return E2Val.FromNumber( Math.Asin( Math.Clamp( ArgN( a, 0 ), -1, 1 ) ) );
			case "acosr": return E2Val.FromNumber( Math.Acos( Math.Clamp( ArgN( a, 0 ), -1, 1 ) ) );
			case "atanr": return E2Val.FromNumber( a.Count >= 2 ? Math.Atan2( ArgN( a, 0 ), ArgN( a, 1 ) ) : Math.Atan( ArgN( a, 0 ) ) );
			case "sinh": return E2Val.FromNumber( Math.Sinh( ArgN( a, 0 ) ) );
			case "cosh": return E2Val.FromNumber( Math.Cosh( ArgN( a, 0 ) ) );
			case "tanh": return E2Val.FromNumber( Math.Tanh( ArgN( a, 0 ) ) );
			case "sqrt": return E2Val.FromNumber( Math.Sqrt( Math.Max( 0, ArgN( a, 0 ) ) ) );
			case "cbrt": return E2Val.FromNumber( Math.Cbrt( ArgN( a, 0 ) ) );
			case "exp": return E2Val.FromNumber( Math.Exp( ArgN( a, 0 ) ) );
			case "ln": return E2Val.FromNumber( Math.Log( Math.Max( 1e-12, ArgN( a, 0 ) ) ) );
			case "log10": return E2Val.FromNumber( Math.Log10( Math.Max( 1e-12, ArgN( a, 0 ) ) ) );
			case "log": return E2Val.FromNumber( a.Count >= 2 ? Math.Log( Math.Max( 1e-12, ArgN( a, 0 ) ), Math.Max( 1e-12, ArgN( a, 1 ) ) ) : Math.Log( Math.Max( 1e-12, ArgN( a, 0 ) ) ) );
			case "floor": return E2Val.FromNumber( Math.Floor( ArgN( a, 0 ) ) );
			case "ceil": return E2Val.FromNumber( Math.Ceiling( ArgN( a, 0 ) ) );
			case "round":
				{
					int dec = (int)ArgN( a, 1, 0 );
					return E2Val.FromNumber( Math.Round( ArgN( a, 0 ), Math.Clamp( dec, 0, 12 ) ) );
				}
			case "clamp":
				if ( a.Count >= 3 && a[0].Type == E2Type.Vector )
					return E2Val.FromVector( new Vector3(
						Math.Clamp( a[0].Vec.x, (float)ArgN( a, 1 ), (float)ArgN( a, 2 ) ),
						Math.Clamp( a[0].Vec.y, (float)ArgN( a, 1 ), (float)ArgN( a, 2 ) ),
						Math.Clamp( a[0].Vec.z, (float)ArgN( a, 1 ), (float)ArgN( a, 2 ) ) ) );
				return E2Val.FromNumber( Math.Clamp( ArgN( a, 0 ), ArgN( a, 1 ), ArgN( a, 2 ) ) );
			case "inrange":
				{
					var v = ArgN( a, 0 );
					return E2Val.FromBool( v >= ArgN( a, 1 ) && v <= ArgN( a, 2 ) );
				}
			case "sign": return E2Val.FromNumber( Math.Sign( ArgN( a, 0 ) ) );
			case "min": return E2Val.FromNumber( a.Count > 0 ? a.Min( x => x.AsNumber() ) : 0 );
			case "max": return E2Val.FromNumber( a.Count > 0 ? a.Max( x => x.AsNumber() ) : 0 );
			case "mod": { var d = ArgN( a, 1 ); return d == 0 ? E2Val.Zero : E2Val.FromNumber( ArgN( a, 0 ) % d ); }
			case "random":
				if ( a.Count == 0 ) return E2Val.FromNumber( Random.Shared.Float( 0f, 1f ) );
				if ( a.Count == 1 ) return E2Val.FromNumber( Random.Shared.Float( 0f, (float)ArgN( a, 0 ) ) );
				return E2Val.FromNumber( Random.Shared.Float( (float)ArgN( a, 0 ), (float)ArgN( a, 1 ) ) );
			case "randint":
				if ( a.Count == 1 ) return E2Val.FromNumber( Random.Shared.Int( 1, Math.Max( 1, (int)ArgN( a, 0 ) ) ) );
				return E2Val.FromNumber( Random.Shared.Int( (int)ArgN( a, 0 ), (int)ArgN( a, 1 ) ) );
			case "toRad": return E2Val.FromNumber( ArgN( a, 0 ) * D2R );
			case "toDeg": return E2Val.FromNumber( ArgN( a, 0 ) * R2D );
			case "angnorm":
				if ( a.Count > 0 && a[0].Type == E2Type.Angle )
					return E2Val.FromAngle( new Angles( NormAng( a[0].Ang.pitch ), NormAng( a[0].Ang.yaw ), NormAng( a[0].Ang.roll ) ) );
				return E2Val.FromNumber( NormAng( (float)ArgN( a, 0 ) ) );
			case "positive":
				if ( a.Count > 0 && a[0].Type == E2Type.Vector )
					return E2Val.FromVector( new Vector3( MathF.Abs( a[0].Vec.x ), MathF.Abs( a[0].Vec.y ), MathF.Abs( a[0].Vec.z ) ) );
				return E2Val.FromNumber( Math.Abs( ArgN( a, 0 ) ) );
			case "shiftL": return E2Val.FromNumber( (long)ArgN( a, 0 ) << (int)ArgN( a, 1 ) );
			case "shiftR": return E2Val.FromNumber( (long)ArgN( a, 0 ) >> (int)ArgN( a, 1 ) );
			case "bAnd": return E2Val.FromNumber( (long)ArgN( a, 0 ) & (long)ArgN( a, 1 ) );
			case "bOr": return E2Val.FromNumber( (long)ArgN( a, 0 ) | (long)ArgN( a, 1 ) );
			case "bXor": return E2Val.FromNumber( (long)ArgN( a, 0 ) ^ (long)ArgN( a, 1 ) );
			case "bNot": return E2Val.FromNumber( ~(long)ArgN( a, 0 ) );
			case "select":
				{
					int idx = (int)ArgN( a, 0 );
					return idx >= 1 && idx < a.Count ? a[idx] : E2Val.Zero;
				}
			case "mix":
				{
					float t = (float)ArgN( a, 2 );
					if ( a.Count >= 3 && a[0].Type == E2Type.Vector )
						return E2Val.FromVector( Vector3.Lerp( a[0].Vec, a[1].AsVector(), t ) );
					return E2Val.FromNumber( ArgN( a, 0 ) + (ArgN( a, 1 ) - ArgN( a, 0 )) * t );
				}

			// Constructors
			case "vec":
				if ( a.Count == 0 ) return E2Val.FromVector( Vector3.Zero );
				if ( a.Count == 1 ) return E2Val.FromVector( a[0].Type == E2Type.Vector ? a[0].Vec : new Vector3( (float)ArgN( a, 0 ) ) );
				return E2Val.FromVector( new Vector3( (float)ArgN( a, 0 ), (float)ArgN( a, 1 ), (float)ArgN( a, 2 ) ) );
			case "vec2":
				return E2Val.FromVector2( new Vector2( (float)ArgN( a, 0 ), (float)ArgN( a, 1 ) ) );
			case "vec4":
				return E2Val.FromVector4( new Vector4( (float)ArgN( a, 0 ), (float)ArgN( a, 1 ), (float)ArgN( a, 2 ), (float)ArgN( a, 3 ) ) );
			case "ang":
				if ( a.Count == 0 ) return E2Val.FromAngle( Angles.Zero );
				if ( a.Count == 1 ) return E2Val.FromAngle( a[0].Type == E2Type.Angle ? a[0].Ang : new Angles( (float)ArgN( a, 0 ), (float)ArgN( a, 0 ), (float)ArgN( a, 0 ) ) );
				return E2Val.FromAngle( new Angles( (float)ArgN( a, 0 ), (float)ArgN( a, 1 ), (float)ArgN( a, 2 ) ) );
			case "array":
				{
					var arr = new E2Array();
					foreach ( var item in a ) arr.Push( item );
					return E2Val.FromArray( arr );
				}
			case "table":
				{
					var tbl = new E2Table();
					for ( int i = 0; i < a.Count; i++ ) tbl.Set( (i + 1).ToString(), a[i] );
					return E2Val.FromTable( tbl );
				}
			case "toString": return E2Val.FromString( ArgS( a, 0 ) );
			case "toNumber": return E2Val.FromNumber( ArgN( a, 0 ) );
			case "toChar": return E2Val.FromString( ((char)Math.Clamp( (int)ArgN( a, 0 ), 0, 65535 )).ToString() );
			case "toByte": { var s = ArgS( a, 0 ); return E2Val.FromNumber( s.Length > 0 ? (int)s[0] : 0 ); }
			case "format": return E2Val.FromString( FormatString( ArgS( a, 0 ), a.Skip( 1 ).ToList() ) );

			// Ranger
			case "rangerPersist": RangerPersist = ArgN( a, 0 ) != 0; return E2Val.VoidVal;
			case "rangerHitWater": RangerHitWater = ArgN( a, 0 ) != 0; return E2Val.VoidVal;
			case "rangerHitEntities": RangerHitEntities = ArgN( a, 0 ) != 0; return E2Val.VoidVal;
			case "rangerDefaultZero": RangerDefaultZero = ArgN( a, 0 ) != 0; return E2Val.VoidVal;
			case "rangerReset": ResetRangerState(); return E2Val.VoidVal;
			case "rangerFilter":
				foreach ( var item in a )
				{
					if ( item.Type == E2Type.Entity && item.Ent.IsValid() ) RangerFilter.Add( item.Ent );
					else if ( item.Type == E2Type.Array && item.Arr is not null )
						foreach ( var sub in item.Arr.Items ) if ( sub.Ent.IsValid() ) RangerFilter.Add( sub.Ent );
				}
				return E2Val.VoidVal;
			case "ranger":
				{
					float dist = (float)ArgN( a, 0, 100 );
					var origin = Chip.IsValid() ? Chip.WorldPosition : Vector3.Zero;
					var dir = Chip.IsValid() ? Chip.WorldRotation.Up : Vector3.Up;
					return RunRanger( origin, origin + dir * dist, dist );
				}
			case "rangerOffset":
				{
					if ( a.Count >= 3 )
					{
						float dist = (float)ArgN( a, 0 );
						var from = ArgV( a, 1 );
						var dir = ArgV( a, 2 ).Normal;
						return RunRanger( from, from + dir * dist, dist );
					}
					var p1 = ArgV( a, 0 );
					var p2 = ArgV( a, 1 );
					return RunRanger( p1, p2, p1.Distance( p2 ) );
				}

			// Holograms
			case "holoCreate": return HoloCreate( a );
			case "holoPos": { if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var h ) && h.IsValid() ) h.WorldPosition = ArgV( a, 1 ); return E2Val.VoidVal; }
			case "holoAng": { if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var h ) && h.IsValid() ) h.WorldRotation = ArgA( a, 1 ).ToRotation(); return E2Val.VoidVal; }
			case "holoScale": { if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var h ) && h.IsValid() ) h.WorldScale = ArgV( a, 1 ); return E2Val.VoidVal; }
			case "holoScaleUnits":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var hu ) && hu.IsValid() )
				{
					var mr = hu.GetComponent<ModelRenderer>();
					var sz = mr?.Model?.Bounds.Size ?? new Vector3( 12, 12, 12 );
					var target = ArgV( a, 1 );
					hu.WorldScale = new Vector3( sz.x > 0.01f ? target.x / sz.x : 1f, sz.y > 0.01f ? target.y / sz.y : 1f, sz.z > 0.01f ? target.z / sz.z : 1f );
				}
				return E2Val.VoidVal;
			case "holoModel":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var hm ) && hm.IsValid() )
				{
					var mr = hm.GetComponent<ModelRenderer>();
					var mdl = ResolveHoloModel( ArgS( a, 1 ) );
					if ( mr.IsValid() && mdl is not null ) mr.Model = mdl;
				}
				return E2Val.VoidVal;
			case "holoColor":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var hc ) && hc.IsValid() )
				{
					var mr = hc.GetComponent<ModelRenderer>();
					if ( mr.IsValid() )
					{
						var c = ArgV( a, 1 );
						float alpha = a.Count >= 3 ? (float)ArgN( a, 2 ) / 255f : mr.Tint.a;
						mr.Tint = new Color( c.x / 255f, c.y / 255f, c.z / 255f, Math.Clamp( alpha, 0f, 1f ) );
					}
				}
				return E2Val.VoidVal;
			case "holoAlpha":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var ha ) && ha.IsValid() )
				{
					var mr = ha.GetComponent<ModelRenderer>();
					if ( mr.IsValid() ) mr.Tint = mr.Tint.WithAlpha( Math.Clamp( (float)ArgN( a, 1 ) / 255f, 0f, 1f ) );
				}
				return E2Val.VoidVal;
			case "holoMaterial":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var hmat ) && hmat.IsValid() )
				{
					var mr = hmat.GetComponent<ModelRenderer>();
					var matPath = ArgS( a, 1 );
					if ( mr.IsValid() )
						mr.MaterialOverride = string.IsNullOrWhiteSpace( matPath ) ? null : Material.Load( matPath );
				}
				return E2Val.VoidVal;
			case "holoParent":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var hp ) && hp.IsValid() )
				{
					GameObject parent = a.Count >= 2 && a[1].Type == E2Type.Number
						? (Holos.TryGetValue( (int)ArgN( a, 1 ), out var ph ) ? ph : null)
						: ArgE( a, 1 );
					if ( parent.IsValid() ) hp.SetParent( parent, true );
				}
				return E2Val.VoidVal;
			case "holoUnparent":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var hup ) && hup.IsValid() )
					hup.SetParent( null, true );
				return E2Val.VoidVal;
			case "holoDelete":
				{
					int idx = (int)ArgN( a, 0 );
					if ( Holos.TryGetValue( idx, out var hd ) ) { if ( hd.IsValid() ) hd.Destroy(); Holos.Remove( idx ); }
					return E2Val.VoidVal;
				}
			case "holoDeleteAll":
				foreach ( var h in Holos.Values ) if ( h.IsValid() ) h.Destroy();
				Holos.Clear();
				return E2Val.VoidVal;
			case "holoEntity":
				return E2Val.FromEntity( Holos.TryGetValue( (int)ArgN( a, 0 ), out var he ) && he.IsValid() ? he : null );
			case "holoCanCreate": return E2Val.FromBool( Holos.Count < MaxHolos );
			case "holoRemainingSpawns": return E2Val.FromNumber( Math.Max( 0, MaxHolos - Holos.Count ) );
			case "holoShadow":
				if ( Holos.TryGetValue( (int)ArgN( a, 0 ), out var hs ) && hs.IsValid() )
				{
					var mr = hs.GetComponent<ModelRenderer>();
					if ( mr.IsValid() ) mr.RenderType = ArgN( a, 1 ) != 0 ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
				}
				return E2Val.VoidVal;

			// Sounds
			case "soundPlay":
				{
					var id = ArgS( a, 0 );
					var path = ArgS( a, 2 );
					if ( Sounds.TryGetValue( id, out var old ) && old.IsValid() ) old.Stop();
					if ( !string.IsNullOrWhiteSpace( path ) && Chip.IsValid() )
					{
						var sh = Sound.Play( path, Chip.WorldPosition );
						if ( sh.IsValid() ) Sounds[id] = sh;
					}
					return E2Val.VoidVal;
				}
			case "soundStop":
				{
					var id = ArgS( a, 0 );
					if ( Sounds.TryGetValue( id, out var s ) ) { if ( s.IsValid() ) s.Stop(); Sounds.Remove( id ); }
					return E2Val.VoidVal;
				}
			case "soundPitch":
				if ( Sounds.TryGetValue( ArgS( a, 0 ), out var sp ) && sp.IsValid() )
					sp.Pitch = Math.Clamp( (float)ArgN( a, 1, 100 ) / 100f, 0.05f, 4f );
				return E2Val.VoidVal;
			case "soundVolume":
				if ( Sounds.TryGetValue( ArgS( a, 0 ), out var sv ) && sv.IsValid() )
					sv.Volume = Math.Clamp( (float)ArgN( a, 1, 1 ), 0f, 2f );
				return E2Val.VoidVal;
			case "soundPurge":
				foreach ( var s in Sounds.Values ) if ( s.IsValid() ) s.Stop();
				Sounds.Clear();
				return E2Val.VoidVal;
		}

		return E2Val.Zero;
	}

	private E2Val CallMethod( E2Val self, string name, List<E2Val> a )
	{
		switch ( self.Type )
		{
			case E2Type.Vector: return CallVectorMethod( self.Vec, name, a );
			case E2Type.Vector2: return CallVector2Method( self.Vec2, name, a );
			case E2Type.Angle: return CallAngleMethod( self.Ang, name, a );
			case E2Type.String: return CallStringMethod( self.Str ?? "", name, a );
			case E2Type.Entity: return CallEntityMethod( self.Ent, name, a );
			case E2Type.Array: return CallArrayMethod( self.Arr, name, a );
			case E2Type.Table: return CallTableMethod( self.Tbl, name, a );
			case E2Type.Ranger: return CallRangerMethod( self.Rng, name );
			case E2Type.Wirelink:
				if ( name == "entity" ) return E2Val.FromEntity( self.WL?.Target );
				if ( name == "isValid" ) return E2Val.FromBool( self.WL is not null && self.WL.Target.IsValid() );
				return E2Val.Zero;
			case E2Type.Number:
				if ( name == "toString" ) return E2Val.FromString( self.AsString() );
				return E2Val.Zero;
		}
		return E2Val.Zero;
	}

	private E2Val CallVectorMethod( Vector3 v, string m, List<E2Val> a )
	{
		return m switch
		{
			"x" => E2Val.FromNumber( v.x ),
			"y" => E2Val.FromNumber( v.y ),
			"z" => E2Val.FromNumber( v.z ),
			"setX" => E2Val.FromVector( v.WithX( (float)ArgN( a, 0 ) ) ),
			"setY" => E2Val.FromVector( v.WithY( (float)ArgN( a, 0 ) ) ),
			"setZ" => E2Val.FromVector( v.WithZ( (float)ArgN( a, 0 ) ) ),
			"length" => E2Val.FromNumber( v.Length ),
			"length2" => E2Val.FromNumber( v.LengthSquared ),
			"distance" => E2Val.FromNumber( v.Distance( ArgV( a, 0 ) ) ),
			"distance2" => E2Val.FromNumber( v.DistanceSquared( ArgV( a, 0 ) ) ),
			"normalized" => E2Val.FromVector( v.Normal ),
			"dot" => E2Val.FromNumber( Vector3.Dot( v, ArgV( a, 0 ) ) ),
			"cross" => E2Val.FromVector( Vector3.Cross( v, ArgV( a, 0 ) ) ),
			"rotate" => E2Val.FromVector( ArgA( a, 0 ).ToRotation() * v ),
			"toAngle" => E2Val.FromAngle( Rotation.LookAt( v.IsNearZeroLength ? Vector3.Forward : v ).Angles() ),
			"toString" => E2Val.FromString( E2Val.FromVector( v ).AsString() ),
			_ => E2Val.Zero,
		};
	}

	private E2Val CallVector2Method( Vector2 v, string m, List<E2Val> a )
	{
		return m switch
		{
			"x" => E2Val.FromNumber( v.x ),
			"y" => E2Val.FromNumber( v.y ),
			"length" => E2Val.FromNumber( v.Length ),
			"length2" => E2Val.FromNumber( v.LengthSquared ),
			"distance" => E2Val.FromNumber( v.Distance( new Vector2( (float)ArgN( a, 0 ), (float)ArgN( a, 1 ) ) ) ),
			"normalized" => E2Val.FromVector2( v.Normal ),
			_ => E2Val.Zero,
		};
	}

	private E2Val CallAngleMethod( Angles ang, string m, List<E2Val> a )
	{
		return m switch
		{
			"pitch" => E2Val.FromNumber( ang.pitch ),
			"yaw" => E2Val.FromNumber( ang.yaw ),
			"roll" => E2Val.FromNumber( ang.roll ),
			"setPitch" => E2Val.FromAngle( new Angles( (float)ArgN( a, 0 ), ang.yaw, ang.roll ) ),
			"setYaw" => E2Val.FromAngle( new Angles( ang.pitch, (float)ArgN( a, 0 ), ang.roll ) ),
			"setRoll" => E2Val.FromAngle( new Angles( ang.pitch, ang.yaw, (float)ArgN( a, 0 ) ) ),
			"forward" => E2Val.FromVector( ang.Forward ),
			"right" => E2Val.FromVector( ang.ToRotation().Right ),
			"up" => E2Val.FromVector( ang.ToRotation().Up ),
			"toString" => E2Val.FromString( E2Val.FromAngle( ang ).AsString() ),
			_ => E2Val.Zero,
		};
	}

	private E2Val CallStringMethod( string s, string m, List<E2Val> a )
	{
		switch ( m )
		{
			case "length": return E2Val.FromNumber( s.Length );
			case "lower": return E2Val.FromString( s.ToLowerInvariant() );
			case "upper": return E2Val.FromString( s.ToUpperInvariant() );
			case "trim": return E2Val.FromString( s.Trim() );
			case "toNumber": return E2Val.FromNumber( double.TryParse( s, out var d ) ? d : 0 );
			case "left": { int n = Math.Clamp( (int)ArgN( a, 0 ), 0, s.Length ); return E2Val.FromString( s.Substring( 0, n ) ); }
			case "right": { int n = Math.Clamp( (int)ArgN( a, 0 ), 0, s.Length ); return E2Val.FromString( s.Substring( s.Length - n, n ) ); }
			case "sub":
				{
					int start = (int)ArgN( a, 0, 1 );
					int end = a.Count >= 2 ? (int)ArgN( a, 1 ) : s.Length;
					if ( start < 0 ) start = s.Length + start + 1;
					if ( end < 0 ) end = s.Length + end + 1;
					start = Math.Clamp( start, 1, s.Length + 1 );
					end = Math.Clamp( end, 0, s.Length );
					if ( end < start || start > s.Length ) return E2Val.EmptyString;
					return E2Val.FromString( s.Substring( start - 1, end - start + 1 ) );
				}
			case "find":
				{
					var needle = ArgS( a, 0 );
					int start = Math.Clamp( (int)ArgN( a, 1, 1 ) - 1, 0, s.Length );
					int idx = s.IndexOf( needle, start, StringComparison.Ordinal );
					return E2Val.FromNumber( idx >= 0 ? idx + 1 : 0 );
				}
			case "replace":
				{
					var f = ArgS( a, 0 );
					if ( string.IsNullOrEmpty( f ) ) return E2Val.FromString( s );
					return E2Val.FromString( s.Replace( f, ArgS( a, 1 ) ) );
				}
			case "explode":
				{
					var sep = ArgS( a, 0 );
					var arr = new E2Array();
					var parts = string.IsNullOrEmpty( sep ) ? s.Select( c => c.ToString() ).ToArray() : s.Split( sep );
					foreach ( var p in parts ) arr.Push( E2Val.FromString( p ) );
					return E2Val.FromArray( arr );
				}
			case "index":
				{
					int idx = (int)ArgN( a, 0 ) - 1;
					return idx >= 0 && idx < s.Length ? E2Val.FromString( s[idx].ToString() ) : E2Val.EmptyString;
				}
			case "repeat":
				{
					int count = Math.Clamp( (int)ArgN( a, 0 ), 0, 256 );
					var sb = new System.Text.StringBuilder( s.Length * count );
					for ( int i = 0; i < count; i++ ) sb.Append( s );
					return E2Val.FromString( sb.ToString() );
				}
		}
		return E2Val.Zero;
	}

	private E2Val CallArrayMethod( E2Array arr, string m, List<E2Val> a )
	{
		if ( arr is null ) return E2Val.Zero;
		switch ( m )
		{
			case "count": return E2Val.FromNumber( arr.Count );
			case "clear": arr.Items.Clear(); return E2Val.VoidVal;
			case "clone": return E2Val.FromArray( arr.Clone() );
			case "exists": { int i = (int)ArgN( a, 0 ); return E2Val.FromBool( i >= 1 && i <= arr.Count ); }
			case "concat": return E2Val.FromString( string.Join( ArgS( a, 0 ), arr.Items.Select( x => x.AsString() ) ) );
			case "pushNumber": case "pushString": case "pushVector": case "pushAngle": case "pushEntity": case "push":
				arr.Push( a.Count > 0 ? a[0] : E2Val.Zero );
				return E2Val.VoidVal;
			case "popNumber": case "popString": case "popVector": case "popAngle": case "popEntity": case "pop":
				return arr.Pop();
			case "removeNumber": case "removeString": case "removeVector": case "removeAngle": case "removeEntity": case "remove":
				return arr.Remove( (int)ArgN( a, 0 ) );
			case "number": return arr.Get( (int)ArgN( a, 0 ), E2Type.Number );
			case "string": return arr.Get( (int)ArgN( a, 0 ), E2Type.String );
			case "vector": return arr.Get( (int)ArgN( a, 0 ), E2Type.Vector );
			case "angle": return arr.Get( (int)ArgN( a, 0 ), E2Type.Angle );
			case "entity": return arr.Get( (int)ArgN( a, 0 ), E2Type.Entity );
		}
		return E2Val.Zero;
	}

	private E2Val CallTableMethod( E2Table tbl, string m, List<E2Val> a )
	{
		if ( tbl is null ) return E2Val.Zero;
		switch ( m )
		{
			case "count": return E2Val.FromNumber( tbl.Count );
			case "clear": tbl.Map.Clear(); return E2Val.VoidVal;
			case "clone": return E2Val.FromTable( tbl.Clone() );
			case "exists": return E2Val.FromBool( tbl.Map.ContainsKey( E2Table.KeyOf( a.Count > 0 ? a[0] : null ) ) );
			case "remove": tbl.Map.Remove( E2Table.KeyOf( a.Count > 0 ? a[0] : null ) ); return E2Val.VoidVal;
			case "keys":
				{
					var arr = new E2Array();
					foreach ( var k in tbl.Map.Keys ) arr.Push( E2Val.FromString( k ) );
					return E2Val.FromArray( arr );
				}
		}
		return E2Val.Zero;
	}

	private E2Val CallRangerMethod( E2RangerData r, string m )
	{
		if ( r is null ) return E2Val.Zero;
		return m switch
		{
			"hit" => E2Val.FromBool( r.Hit ),
			"distance" => E2Val.FromNumber( r.Distance ),
			"position" or "pos" => E2Val.FromVector( r.Position ),
			"hitNormal" => E2Val.FromVector( r.HitNormal ),
			"entity" => E2Val.FromEntity( r.Entity ),
			"hitWorld" => E2Val.FromBool( r.HitWorld ),
			"startSolid" => E2Val.FromBool( r.StartSolid ),
			"fraction" => E2Val.FromNumber( r.Fraction ),
			_ => E2Val.Zero,
		};
	}

	private E2Val CallEntityMethod( GameObject ent, string m, List<E2Val> a )
	{
		if ( m == "isValid" ) return E2Val.FromBool( ent.IsValid() );
		if ( !ent.IsValid() ) return E2Val.Zero;

		var rb = ent.GetComponent<Rigidbody>();
		var mr = ent.GetComponent<ModelRenderer>();
		var player = ent.GetComponent<Player>();

		switch ( m )
		{
			case "pos": return E2Val.FromVector( ent.WorldPosition );
			case "massCenter": return E2Val.FromVector( rb.IsValid() ? rb.MassCenter : ent.WorldPosition );
			case "angles": return E2Val.FromAngle( ent.WorldRotation.Angles() );
			case "vel": return E2Val.FromVector( rb.IsValid() ? rb.Velocity : Vector3.Zero );
			case "velL": return E2Val.FromVector( rb.IsValid() ? ent.WorldTransform.NormalToLocal( rb.Velocity ) : Vector3.Zero );
			case "angVel": return E2Val.FromAngle( rb.IsValid() ? new Angles( rb.AngularVelocity.y, rb.AngularVelocity.z, rb.AngularVelocity.x ) * (180f / MathF.PI) : Angles.Zero );
			case "angVelVector": return E2Val.FromVector( rb.IsValid() ? rb.AngularVelocity * (180f / MathF.PI) : Vector3.Zero );
			case "forward": return E2Val.FromVector( ent.WorldRotation.Forward );
			case "right": return E2Val.FromVector( ent.WorldRotation.Right );
			case "up": return E2Val.FromVector( ent.WorldRotation.Up );
			case "toWorld": return E2Val.FromVector( ent.WorldTransform.PointToWorld( ArgV( a, 0 ) ) );
			case "toLocal": return E2Val.FromVector( ent.WorldTransform.PointToLocal( ArgV( a, 0 ) ) );
			case "toWorldAxis": return E2Val.FromVector( ent.WorldTransform.NormalToWorld( ArgV( a, 0 ) ) );
			case "toLocalAxis": return E2Val.FromVector( ent.WorldTransform.NormalToLocal( ArgV( a, 0 ) ) );
			case "boxSize": return E2Val.FromVector( mr?.Model?.Bounds.Size ?? Vector3.Zero );
			case "boxCenter": return E2Val.FromVector( mr?.Model?.Bounds.Center ?? Vector3.Zero );
			case "boxMin": return E2Val.FromVector( mr?.Model?.Bounds.Mins ?? Vector3.Zero );
			case "boxMax": return E2Val.FromVector( mr?.Model?.Bounds.Maxs ?? Vector3.Zero );
			case "mass": return E2Val.FromNumber( rb.IsValid() ? rb.Mass : 0 );
			case "setMass": if ( rb.IsValid() && CanModify( ent ) ) rb.MassOverride = Math.Clamp( (float)ArgN( a, 0 ), 0.1f, 50000f ); return E2Val.VoidVal;
			case "applyForce": if ( rb.IsValid() && CanModify( ent ) ) rb.ApplyImpulse( ArgV( a, 0 ) ); return E2Val.VoidVal;
			case "applyOffsetForce": if ( rb.IsValid() && CanModify( ent ) ) rb.ApplyImpulseAt( ArgV( a, 1 ), ArgV( a, 0 ) ); return E2Val.VoidVal;
			case "applyTorque": if ( rb.IsValid() && CanModify( ent ) ) rb.ApplyTorque( ArgV( a, 0 ) ); return E2Val.VoidVal;
			case "applyAngForce":
				if ( rb.IsValid() && CanModify( ent ) )
				{
					var af = ArgA( a, 0 );
					rb.ApplyTorque( new Vector3( af.roll, af.pitch, af.yaw ) );
				}
				return E2Val.VoidVal;
			case "setColor":
				if ( mr.IsValid() && CanModify( ent ) )
				{
					var c = ArgV( a, 0 );
					float alpha = a.Count >= 2 ? (float)ArgN( a, 1 ) / 255f : mr.Tint.a;
					mr.Tint = new Color( c.x / 255f, c.y / 255f, c.z / 255f, Math.Clamp( alpha, 0f, 1f ) );
				}
				return E2Val.VoidVal;
			case "getColor":
				return mr.IsValid() ? E2Val.FromVector( new Vector3( mr.Tint.r * 255f, mr.Tint.g * 255f, mr.Tint.b * 255f ) ) : E2Val.FromVector( new Vector3( 255, 255, 255 ) );
			case "setAlpha":
				if ( mr.IsValid() && CanModify( ent ) ) mr.Tint = mr.Tint.WithAlpha( Math.Clamp( (float)ArgN( a, 0 ) / 255f, 0f, 1f ) );
				return E2Val.VoidVal;
			case "setMaterial":
				if ( mr.IsValid() && CanModify( ent ) )
				{
					var mp = ArgS( a, 0 );
					mr.MaterialOverride = string.IsNullOrWhiteSpace( mp ) ? null : Material.Load( mp );
				}
				return E2Val.VoidVal;
			case "model": return E2Val.FromString( mr?.Model?.Name ?? "" );
			case "name": return E2Val.FromString( player.IsValid() ? (player.Network.Owner?.DisplayName ?? ent.Name) : ent.Name );
			case "isPlayer": return E2Val.FromBool( player.IsValid() );
			case "isAlive": return E2Val.FromBool( player.IsValid() && player.Active );
			case "isFrozen": return E2Val.FromBool( rb.IsValid() && !rb.MotionEnabled );
			case "propFreeze": if ( rb.IsValid() && CanModify( ent ) ) rb.MotionEnabled = ArgN( a, 0 ) == 0; return E2Val.VoidVal;
			case "setPos": if ( CanModify( ent ) ) ent.WorldPosition = ArgV( a, 0 ); return E2Val.VoidVal;
			case "setAng": if ( CanModify( ent ) ) ent.WorldRotation = ArgA( a, 0 ).ToRotation(); return E2Val.VoidVal;
			case "eyePos": case "shootPos": return E2Val.FromVector( player.IsValid() ? player.EyeTransform.Position : ent.WorldPosition );
			case "eye": return E2Val.FromVector( player.IsValid() ? player.EyeTransform.Forward : ent.WorldRotation.Forward );
			case "aimPos":
				if ( player.IsValid() && Chip.IsValid() && Chip.Scene.IsValid() )
				{
					var tr = Chip.Scene.Trace.Ray( player.EyeTransform.Position, player.EyeTransform.Position + player.EyeTransform.Forward * 16384f ).IgnoreGameObjectHierarchy( ent ).Run();
					return E2Val.FromVector( tr.EndPosition );
				}
				return E2Val.FromVector( ent.WorldPosition );
			case "aimEntity":
				if ( player.IsValid() && Chip.IsValid() && Chip.Scene.IsValid() )
				{
					var tr = Chip.Scene.Trace.Ray( player.EyeTransform.Position, player.EyeTransform.Position + player.EyeTransform.Forward * 16384f ).IgnoreGameObjectHierarchy( ent ).Run();
					return E2Val.FromEntity( tr.GameObject );
				}
				return E2Val.FromEntity( null );
			case "bearing":
				{
					var local = ent.WorldTransform.PointToLocal( ArgV( a, 0 ) );
					return E2Val.FromNumber( -Math.Atan2( local.y, local.x ) * (180.0 / Math.PI) );
				}
			case "elevation":
				{
					var local = ent.WorldTransform.PointToLocal( ArgV( a, 0 ) );
					var horiz = MathF.Sqrt( local.x * local.x + local.y * local.y );
					return E2Val.FromNumber( Math.Atan2( local.z, horiz ) * (180.0 / Math.PI) );
				}
			case "heading":
				{
					var local = ent.WorldTransform.PointToLocal( ArgV( a, 0 ) );
					var horiz = MathF.Sqrt( local.x * local.x + local.y * local.y );
					float elev = (float)(Math.Atan2( local.z, horiz ) * (180.0 / Math.PI));
					float bear = (float)(-Math.Atan2( local.y, local.x ) * (180.0 / Math.PI));
					return E2Val.FromAngle( new Angles( elev, bear, 0f ) );
				}
			case "wirelink": return E2Val.FromWirelink( ent );
		}
		return E2Val.Zero;
	}

	private bool CanModify( GameObject ent )
	{
		if ( !ent.IsValid() || !Chip.IsValid() ) return false;
		if ( ent == Chip.GameObject ) return true;
		if ( Holos.Values.Contains( ent ) ) return true;
		if ( ent.GetComponent<Player>().IsValid() ) return false;
		return ent.Tags.Has( "removable" );
	}

	private GameObject FindOwnerPlayer()
	{
		if ( !Chip.IsValid() || !Chip.Scene.IsValid() ) return null;
		var ownerConn = Chip.Network.Owner;
		foreach ( var p in Chip.Scene.GetAllComponents<Player>() )
		{
			if ( !p.IsValid() ) continue;
			if ( ownerConn is null || p.Network.Owner == ownerConn )
				return p.GameObject;
		}
		return null;
	}

	private E2Val RunRanger( Vector3 from, Vector3 to, float maxDist )
	{
		var data = new E2RangerData { Distance = RangerDefaultZero ? 0f : maxDist, Position = to, Fraction = 1f };
		if ( !Chip.IsValid() || !Chip.Scene.IsValid() ) return E2Val.FromRanger( data );

		var ray = Chip.Scene.Trace.Ray( from, to ).IgnoreGameObjectHierarchy( Chip.GameObject );
		foreach ( var f in RangerFilter )
			if ( f.IsValid() ) ray = ray.IgnoreGameObjectHierarchy( f );
		if ( !RangerHitEntities ) ray = ray.WithTag( "world" );

		var tr = ray.Run();
		data.Hit = tr.Hit;
		data.StartSolid = tr.StartedSolid;
		data.Fraction = tr.Fraction;
		data.Distance = tr.Hit ? tr.Distance : (RangerDefaultZero ? 0f : maxDist);
		data.Position = tr.Hit ? tr.HitPosition : to;
		data.HitNormal = tr.Normal;
		data.Entity = tr.GameObject;
		data.HitWorld = tr.Hit && (tr.GameObject is null || tr.GameObject.Tags.Has( "world" ));
		return E2Val.FromRanger( data );
	}

	private E2Val HoloCreate( List<E2Val> a )
	{
		if ( !Chip.IsValid() || !Networking.IsHost ) return E2Val.FromEntity( null );
		int idx = (int)ArgN( a, 0 );
		if ( !Holos.ContainsKey( idx ) && Holos.Count >= MaxHolos ) return E2Val.FromEntity( null );

		if ( !Holos.TryGetValue( idx, out var go ) || !go.IsValid() )
		{
			go = new GameObject( true, $"E2 Holo {idx}" );
			var mr = go.AddComponent<ModelRenderer>();
			mr.Model = Model.Cube;
			go.WorldPosition = Chip.WorldPosition;
			go.WorldRotation = Chip.WorldRotation;
			go.WorldScale = new Vector3( 0.24f, 0.24f, 0.24f ); // 12-inch GMod holo default (Model.Cube is 50u)
			go.NetworkSpawn( true, null );
			Holos[idx] = go;
		}

		if ( a.Count >= 2 ) go.WorldPosition = ArgV( a, 1 );
		if ( a.Count >= 3 ) go.WorldScale = ArgV( a, 2 ) * 0.24f;
		if ( a.Count >= 4 ) go.WorldRotation = ArgA( a, 3 ).ToRotation();
		if ( a.Count >= 5 )
		{
			var mr = go.GetComponent<ModelRenderer>();
			var c = ArgV( a, 4 );
			if ( mr.IsValid() ) mr.Tint = new Color( c.x / 255f, c.y / 255f, c.z / 255f, 1f );
		}
		if ( a.Count >= 6 )
		{
			var mr = go.GetComponent<ModelRenderer>();
			var mdl = ResolveHoloModel( ArgS( a, 5 ) );
			if ( mr.IsValid() && mdl is not null ) mr.Model = mdl;
		}
		return E2Val.FromEntity( go );
	}

	private static Model ResolveHoloModel( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) ) return Model.Cube;
		var low = name.Trim().ToLowerInvariant();
		if ( low == "cube" || low == "hqcube" ) return Model.Cube;
		if ( low == "sphere" || low == "hqsphere" || low == "icosphere" ) return Model.Sphere;
		if ( low == "cylinder" || low == "hqcylinder" ) return Model.Load( "models/dev/cylinder.vmdl" ) ?? Model.Cube;
		if ( low == "plane" ) return Model.Plane;
		if ( WireSpawner.IsModelAvailable( name ) ) return Model.Load( name );
		return Model.Cube;
	}

	private static float NormAng( float a )
	{
		a %= 360f;
		if ( a > 180f ) a -= 360f;
		if ( a < -180f ) a += 360f;
		return a;
	}

	private static string FormatString( string fmt, List<E2Val> args )
	{
		var sb = new System.Text.StringBuilder();
		int ai = 0;
		for ( int i = 0; i < fmt.Length; i++ )
		{
			if ( fmt[i] == '%' && i + 1 < fmt.Length )
			{
				char next = fmt[i + 1];
				if ( next == '%' ) { sb.Append( '%' ); i++; continue; }
				int j = i + 1;
				while ( j < fmt.Length && (char.IsDigit( fmt[j] ) || fmt[j] == '.' || fmt[j] == '-' || fmt[j] == '+') ) j++;
				if ( j < fmt.Length )
				{
					char spec = fmt[j];
					var v = ai < args.Count ? args[ai++] : E2Val.Zero;
					sb.Append( spec switch
					{
						'd' or 'i' => ((long)v.AsNumber()).ToString(),
						'f' or 'g' => v.AsNumber().ToString( "0.###" ),
						's' => v.AsString(),
						_ => v.AsString(),
					} );
					i = j;
					continue;
				}
			}
			sb.Append( fmt[i] );
		}
		return sb.ToString();
	}
}
