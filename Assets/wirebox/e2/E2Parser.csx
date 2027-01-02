/// <summary>
/// Expression 2 Lexer, Preprocessor (@name/@inputs/@outputs/@persist/@trigger/@model),
/// and Recursive-Descent Parser producing a compact AST for E2Runtime.
/// </summary>
public enum E2TokKind
{
	EOF,
	Number,
	String,
	Ident,
	Newline,
	LParen, RParen,
	LBrace, RBrace,
	LBracket, RBracket,
	Comma, Colon, Semicolon, Question,
	Plus, Minus, Star, Slash, Percent, Caret,
	Assign, PlusAssign, MinusAssign, StarAssign, SlashAssign, PercentAssign,
	PlusPlus, MinusMinus,
	Eq, NotEq, Lt, Le, Gt, Ge,
	And, Or, Bang, Tilde, Dollar, Arrow,
	BitAnd, BitOr, BitXor, Shl, Shr, Elvis
}

public sealed class E2Tok
{
	public E2TokKind Kind;
	public string Text;
	public double Num;
	public int Line;
}

public sealed class E2Branch
{
	public E2Expr Cond;
	public List<E2Stmt> Body;
	public E2Branch( E2Expr cond, List<E2Stmt> body ) { Cond = cond; Body = body; }
}

public sealed class E2Stmt
{
	public string Kind; // "block","expr","if","while","for","foreach","switch","break","continue","return","funcdef"
	public int Line;
	public E2Expr Expr;
	public E2Expr Cond;
	public E2Expr Start;
	public E2Expr End;
	public E2Expr Step;
	public string VarName;
	public string ValName;
	public E2Type ValType;
	public List<E2Stmt> Body;
	public List<E2Branch> ElseIfs;
	public List<E2Stmt> ElseBody;
	public List<E2Branch> Cases;
	public E2FuncDef Func;
}

public sealed class E2FuncDef
{
	public string Name;
	public E2Type SelfType;
	public E2Type ReturnType;
	public List<E2PortDecl> Params = new();
	public List<E2Stmt> Body = new();
}

public sealed class E2Expr
{
	public string Kind; // "num","str","var","unary","binary","ternary","assign","call","method","index","postinc","local"
	public int Line;
	public double Num;
	public string Str;
	public string Op;
	public E2Expr Left;
	public E2Expr Right;
	public E2Expr Third;
	public List<E2Expr> Args;
	public E2Type IndexType;
	public bool IsLocal;
}

public sealed class E2Program
{
	public E2Header Header = new();
	public List<E2Stmt> Statements = new();
	public Dictionary<string, E2FuncDef> Functions = new( StringComparer.Ordinal );
}

public static class E2Parser
{
	public static E2Program Parse( string source )
	{
		var program = new E2Program();
		var cleaned = Preprocess( source ?? "", program.Header );
		var tokens = Tokenize( cleaned );
		var parser = new ParserState( tokens, program );
		program.Statements = parser.ParseBlock( stopAtBrace: false );
		return program;
	}

	private static string Preprocess( string source, E2Header header )
	{
		var lines = source.Replace( "\r\n", "\n" ).Replace( "\r", "\n" ).Split( '\n' );
		var sb = new System.Text.StringBuilder( source.Length );
		bool inBlockComment = false;

		for ( int i = 0; i < lines.Length; i++ )
		{
			var raw = lines[i];
			var stripped = StripComments( raw, ref inBlockComment );
			var trim = stripped.Trim();

			if ( trim.StartsWith( "@" ) )
			{
				ParseDirective( trim, header );
				sb.Append( '\n' ); // preserve line numbers
			}
			else
			{
				sb.Append( stripped ).Append( '\n' );
			}
		}

		return sb.ToString();
	}

	private static string StripComments( string line, ref bool inBlock )
	{
		var sb = new System.Text.StringBuilder( line.Length );
		bool inStr = false;
		for ( int i = 0; i < line.Length; i++ )
		{
			char c = line[i];
			char next = i + 1 < line.Length ? line[i + 1] : '\0';

			if ( inBlock )
			{
				if ( c == ']' && next == '#' ) { inBlock = false; i++; }
				continue;
			}

			if ( inStr )
			{
				sb.Append( c );
				if ( c == '\\' && i + 1 < line.Length ) { sb.Append( next ); i++; }
				else if ( c == '"' ) inStr = false;
				continue;
			}

			if ( c == '"' ) { inStr = true; sb.Append( c ); continue; }
			if ( c == '#' && next == '[' ) { inBlock = true; i++; continue; }
			if ( c == '#' ) break;
			sb.Append( c );
		}
		return sb.ToString();
	}

	private static void ParseDirective( string line, E2Header header )
	{
		var space = line.IndexOfAny( new[] { ' ', '\t' } );
		var dir = (space < 0 ? line.Substring( 1 ) : line.Substring( 1, space - 1 )).ToLowerInvariant();
		var rest = space < 0 ? "" : line.Substring( space + 1 ).Trim();

		if ( dir == "name" ) { if ( !string.IsNullOrEmpty( rest ) ) header.Name = rest; return; }
		if ( dir == "model" ) { header.Model = rest.Trim( '"' ); return; }
		if ( dir == "strict" ) { header.Strict = true; return; }
		if ( dir == "trigger" )
		{
			header.TriggerAll = false;
			if ( string.Equals( rest, "none", StringComparison.OrdinalIgnoreCase ) ) { header.TriggerNone = true; return; }
			if ( string.Equals( rest, "all", StringComparison.OrdinalIgnoreCase ) ) { header.TriggerAll = true; return; }
			foreach ( var tok in rest.Split( new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries ) )
				header.Triggers.Add( tok );
			return;
		}

		List<E2PortDecl> target = dir switch
		{
			"inputs" => header.Inputs,
			"outputs" => header.Outputs,
			"persist" => header.Persists,
			_ => null,
		};
		if ( target is null || string.IsNullOrWhiteSpace( rest ) ) return;

		// Parse both "A B:vector" and "[C D E]:string"
		int p = 0;
		while ( p < rest.Length )
		{
			while ( p < rest.Length && (rest[p] == ' ' || rest[p] == '\t' || rest[p] == ',') ) p++;
			if ( p >= rest.Length ) break;

			if ( rest[p] == '[' )
			{
				var close = rest.IndexOf( ']', p + 1 );
				if ( close < 0 ) break;
				var groupNames = rest.Substring( p + 1, close - p - 1 ).Split( new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries );
				p = close + 1;
				var type = E2Type.Number;
				if ( p < rest.Length && rest[p] == ':' )
				{
					p++;
					int ts = p;
					while ( p < rest.Length && char.IsLetterOrDigit( rest[p] ) ) p++;
					type = E2Val.ParseTypeName( rest.Substring( ts, p - ts ) );
				}
				foreach ( var gn in groupNames )
					if ( !target.Any( x => x.Name == gn ) ) target.Add( new E2PortDecl( gn, type ) );
			}
			else
			{
				int ns = p;
				while ( p < rest.Length && (char.IsLetterOrDigit( rest[p] ) || rest[p] == '_') ) p++;
				var name = rest.Substring( ns, p - ns );
				var type = E2Type.Number;
				if ( p < rest.Length && rest[p] == ':' )
				{
					p++;
					int ts = p;
					while ( p < rest.Length && char.IsLetterOrDigit( rest[p] ) ) p++;
					type = E2Val.ParseTypeName( rest.Substring( ts, p - ts ) );
				}
				if ( !string.IsNullOrEmpty( name ) && !target.Any( x => x.Name == name ) )
					target.Add( new E2PortDecl( name, type ) );
			}
		}
	}

	private static List<E2Tok> Tokenize( string src )
	{
		var tokens = new List<E2Tok>();
		int i = 0, line = 1;
		while ( i < src.Length )
		{
			char c = src[i];
			if ( c == ' ' || c == '\t' ) { i++; continue; }
			if ( c == '\n' ) { tokens.Add( new E2Tok { Kind = E2TokKind.Newline, Text = "\n", Line = line } ); line++; i++; continue; }

			if ( c == '"' )
			{
				int startLine = line;
				i++;
				var sb = new System.Text.StringBuilder();
				while ( i < src.Length && src[i] != '"' )
				{
					if ( src[i] == '\\' && i + 1 < src.Length )
					{
						i++;
						sb.Append( src[i] switch { 'n' => '\n', 't' => '\t', 'r' => '\r', '"' => '"', '\\' => '\\', _ => src[i] } );
					}
					else
					{
						if ( src[i] == '\n' ) line++;
						sb.Append( src[i] );
					}
					i++;
				}
				if ( i < src.Length ) i++;
				tokens.Add( new E2Tok { Kind = E2TokKind.String, Text = sb.ToString(), Line = startLine } );
				continue;
			}

			if ( char.IsDigit( c ) || (c == '.' && i + 1 < src.Length && char.IsDigit( src[i + 1] )) )
			{
				int s = i;
				if ( c == '0' && i + 1 < src.Length && (src[i + 1] == 'x' || src[i + 1] == 'X') )
				{
					i += 2;
					long hv = 0;
					while ( i < src.Length )
					{
						char hc = src[i];
						int d = hc >= '0' && hc <= '9' ? hc - '0'
							: hc >= 'a' && hc <= 'f' ? hc - 'a' + 10
							: hc >= 'A' && hc <= 'F' ? hc - 'A' + 10
							: -1;
						if ( d < 0 ) break;
						hv = (hv << 4) | (uint)d;
						i++;
					}
					tokens.Add( new E2Tok { Kind = E2TokKind.Number, Num = hv, Text = src.Substring( s, i - s ), Line = line } );
					continue;
				}
				while ( i < src.Length && (char.IsDigit( src[i] ) || src[i] == '.') ) i++;
				if ( i < src.Length && (src[i] == 'e' || src[i] == 'E') )
				{
					i++;
					if ( i < src.Length && (src[i] == '+' || src[i] == '-') ) i++;
					while ( i < src.Length && char.IsDigit( src[i] ) ) i++;
				}
				var txt = src.Substring( s, i - s );
				double.TryParse( txt, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var val );
				tokens.Add( new E2Tok { Kind = E2TokKind.Number, Num = val, Text = txt, Line = line } );
				continue;
			}

			if ( char.IsLetter( c ) || c == '_' )
			{
				int s = i;
				while ( i < src.Length && (char.IsLetterOrDigit( src[i] ) || src[i] == '_') ) i++;
				tokens.Add( new E2Tok { Kind = E2TokKind.Ident, Text = src.Substring( s, i - s ), Line = line } );
				continue;
			}

			char n = i + 1 < src.Length ? src[i + 1] : '\0';
			E2TokKind two = E2TokKind.EOF;
			if ( c == '+' && n == '=' ) two = E2TokKind.PlusAssign;
			else if ( c == '-' && n == '=' ) two = E2TokKind.MinusAssign;
			else if ( c == '*' && n == '=' ) two = E2TokKind.StarAssign;
			else if ( c == '/' && n == '=' ) two = E2TokKind.SlashAssign;
			else if ( c == '%' && n == '=' ) two = E2TokKind.PercentAssign;
			else if ( c == '+' && n == '+' ) two = E2TokKind.PlusPlus;
			else if ( c == '-' && n == '-' ) two = E2TokKind.MinusMinus;
			else if ( c == '=' && n == '=' ) two = E2TokKind.Eq;
			else if ( c == '!' && n == '=' ) two = E2TokKind.NotEq;
			else if ( c == '<' && n == '=' ) two = E2TokKind.Le;
			else if ( c == '>' && n == '=' ) two = E2TokKind.Ge;
			else if ( c == '-' && n == '>' ) two = E2TokKind.Arrow;
			else if ( c == '&' && n == '&' ) two = E2TokKind.BitAnd;
			else if ( c == '|' && n == '|' ) two = E2TokKind.BitOr;
			else if ( c == '^' && n == '^' ) two = E2TokKind.BitXor;
			else if ( c == '<' && n == '<' ) two = E2TokKind.Shl;
			else if ( c == '>' && n == '>' ) two = E2TokKind.Shr;
			else if ( c == '?' && n == ':' ) two = E2TokKind.Elvis;
			if ( two != E2TokKind.EOF )
			{
				tokens.Add( new E2Tok { Kind = two, Text = src.Substring( i, 2 ), Line = line } );
				i += 2;
				continue;
			}

			E2TokKind one = c switch
			{
				'(' => E2TokKind.LParen, ')' => E2TokKind.RParen,
				'{' => E2TokKind.LBrace, '}' => E2TokKind.RBrace,
				'[' => E2TokKind.LBracket, ']' => E2TokKind.RBracket,
				',' => E2TokKind.Comma, ':' => E2TokKind.Colon, ';' => E2TokKind.Semicolon, '?' => E2TokKind.Question,
				'+' => E2TokKind.Plus, '-' => E2TokKind.Minus, '*' => E2TokKind.Star, '/' => E2TokKind.Slash,
				'%' => E2TokKind.Percent, '^' => E2TokKind.Caret, '=' => E2TokKind.Assign,
				'<' => E2TokKind.Lt, '>' => E2TokKind.Gt,
				'&' => E2TokKind.And, '|' => E2TokKind.Or, '!' => E2TokKind.Bang, '~' => E2TokKind.Tilde, '$' => E2TokKind.Dollar,
				_ => E2TokKind.EOF,
			};
			if ( one == E2TokKind.EOF ) throw new Exception( $"Line {line}: Unexpected character '{c}'" );
			tokens.Add( new E2Tok { Kind = one, Text = c.ToString(), Line = line } );
			i++;
		}
		tokens.Add( new E2Tok { Kind = E2TokKind.EOF, Text = "", Line = line } );
		return tokens;
	}

	private sealed class ParserState
	{
		private readonly List<E2Tok> toks;
		private readonly E2Program prog;
		private int pos;

		public ParserState( List<E2Tok> toks, E2Program prog ) { this.toks = toks; this.prog = prog; }

		E2Tok Cur => pos < toks.Count ? toks[pos] : toks[toks.Count - 1];
		E2Tok Peek( int offset ) => pos + offset < toks.Count ? toks[pos + offset] : toks[toks.Count - 1];
		void SkipNewlines() { while ( Cur.Kind == E2TokKind.Newline || Cur.Kind == E2TokKind.Semicolon ) pos++; }
		bool Match( E2TokKind k ) { if ( Cur.Kind == k ) { pos++; return true; } return false; }
		E2Tok Expect( E2TokKind k, string msg ) { if ( Cur.Kind != k ) throw new Exception( $"Line {Cur.Line}: {msg}" ); return toks[pos++]; }

		public List<E2Stmt> ParseBlock( bool stopAtBrace )
		{
			var list = new List<E2Stmt>();
			while ( true )
			{
				SkipNewlines();
				if ( Cur.Kind == E2TokKind.EOF ) break;
				if ( stopAtBrace && Cur.Kind == E2TokKind.RBrace ) break;
				if ( Cur.Kind == E2TokKind.Ident && (Cur.Text == "case" || Cur.Text == "default") ) break;
				list.Add( ParseStatement() );
			}
			return list;
		}

		List<E2Stmt> ParseBracedBlock()
		{
			SkipNewlines();
			Expect( E2TokKind.LBrace, "Expected '{'" );
			var body = ParseBlock( stopAtBrace: true );
			Expect( E2TokKind.RBrace, "Expected '}'" );
			return body;
		}

		E2Stmt ParseStatement()
		{
			int line = Cur.Line;
			if ( Cur.Kind == E2TokKind.Ident )
			{
				if ( Cur.Text == "if" ) return ParseIf();
				if ( Cur.Text == "while" ) return ParseWhile();
				if ( Cur.Text == "for" ) return ParseFor();
				if ( Cur.Text == "foreach" ) return ParseForEach();
				if ( Cur.Text == "switch" ) return ParseSwitch();
				if ( Cur.Text == "function" ) return ParseFuncDef();
				if ( Cur.Text == "break" ) { pos++; return new E2Stmt { Kind = "break", Line = line }; }
				if ( Cur.Text == "continue" ) { pos++; return new E2Stmt { Kind = "continue", Line = line }; }
				if ( Cur.Text == "return" )
				{
					pos++;
					E2Expr ret = null;
					if ( Cur.Kind != E2TokKind.Newline && Cur.Kind != E2TokKind.RBrace && Cur.Kind != E2TokKind.Semicolon && Cur.Kind != E2TokKind.EOF )
						ret = ParseExpr();
					return new E2Stmt { Kind = "return", Line = line, Expr = ret };
				}
			}

			var expr = ParseExpr();
			return new E2Stmt { Kind = "expr", Line = line, Expr = expr };
		}

		E2Stmt ParseIf()
		{
			int line = Cur.Line;
			pos++; // if
			Expect( E2TokKind.LParen, "Expected '(' after if" );
			var cond = ParseExpr();
			Expect( E2TokKind.RParen, "Expected ')' after if condition" );
			var body = ParseBracedBlock();
			var elseIfs = new List<E2Branch>();
			List<E2Stmt> elseBody = null;

			while ( true )
			{
				int save = pos;
				SkipNewlines();
				if ( Cur.Kind == E2TokKind.Ident && Cur.Text == "elseif" )
				{
					pos++;
					Expect( E2TokKind.LParen, "Expected '(' after elseif" );
					var c = ParseExpr();
					Expect( E2TokKind.RParen, "Expected ')' after elseif condition" );
					elseIfs.Add( new E2Branch( c, ParseBracedBlock() ) );
				}
				else if ( Cur.Kind == E2TokKind.Ident && Cur.Text == "else" )
				{
					pos++;
					elseBody = ParseBracedBlock();
					break;
				}
				else
				{
					pos = save;
					break;
				}
			}
			return new E2Stmt { Kind = "if", Line = line, Cond = cond, Body = body, ElseIfs = elseIfs, ElseBody = elseBody };
		}

		E2Stmt ParseWhile()
		{
			int line = Cur.Line;
			pos++;
			Expect( E2TokKind.LParen, "Expected '(' after while" );
			var cond = ParseExpr();
			Expect( E2TokKind.RParen, "Expected ')' after while condition" );
			return new E2Stmt { Kind = "while", Line = line, Cond = cond, Body = ParseBracedBlock() };
		}

		E2Stmt ParseFor()
		{
			int line = Cur.Line;
			pos++;
			Expect( E2TokKind.LParen, "Expected '(' after for" );
			if ( Cur.Kind == E2TokKind.Ident && Cur.Text == "local" ) pos++;
			var varName = Expect( E2TokKind.Ident, "Expected loop variable" ).Text;
			Expect( E2TokKind.Assign, "Expected '=' in for loop" );
			var start = ParseExpr();
			Expect( E2TokKind.Comma, "Expected ',' in for loop" );
			var end = ParseExpr();
			E2Expr step = null;
			if ( Match( E2TokKind.Comma ) ) step = ParseExpr();
			Expect( E2TokKind.RParen, "Expected ')' after for header" );
			return new E2Stmt { Kind = "for", Line = line, VarName = varName, Start = start, End = end, Step = step, Body = ParseBracedBlock() };
		}

		E2Stmt ParseForEach()
		{
			int line = Cur.Line;
			pos++;
			Expect( E2TokKind.LParen, "Expected '(' after foreach" );
			var keyName = Expect( E2TokKind.Ident, "Expected key variable" ).Text;
			Expect( E2TokKind.Comma, "Expected ',' in foreach" );
			var valName = Expect( E2TokKind.Ident, "Expected value variable" ).Text;
			Expect( E2TokKind.Colon, "Expected ':' and type in foreach" );
			var valType = E2Val.ParseTypeName( Expect( E2TokKind.Ident, "Expected type name" ).Text );
			Expect( E2TokKind.Assign, "Expected '=' in foreach" );
			var target = ParseExpr();
			Expect( E2TokKind.RParen, "Expected ')' after foreach" );
			return new E2Stmt { Kind = "foreach", Line = line, VarName = keyName, ValName = valName, ValType = valType, Expr = target, Body = ParseBracedBlock() };
		}

		E2Stmt ParseSwitch()
		{
			int line = Cur.Line;
			pos++;
			Expect( E2TokKind.LParen, "Expected '(' after switch" );
			var target = ParseExpr();
			Expect( E2TokKind.RParen, "Expected ')' after switch" );
			SkipNewlines();
			Expect( E2TokKind.LBrace, "Expected '{' after switch" );
			var cases = new List<E2Branch>();
			List<E2Stmt> defBody = null;
			while ( true )
			{
				SkipNewlines();
				if ( Cur.Kind == E2TokKind.RBrace || Cur.Kind == E2TokKind.EOF ) break;
				if ( Cur.Kind == E2TokKind.Ident && Cur.Text == "case" )
				{
					pos++;
					var match = ParseExpr();
					Match( E2TokKind.Comma );
					cases.Add( new E2Branch( match, ParseBlock( stopAtBrace: true ) ) );
				}
				else if ( Cur.Kind == E2TokKind.Ident && Cur.Text == "default" )
				{
					pos++;
					Match( E2TokKind.Comma );
					defBody = ParseBlock( stopAtBrace: true );
				}
				else break;
			}
			Expect( E2TokKind.RBrace, "Expected '}' at end of switch" );
			return new E2Stmt { Kind = "switch", Line = line, Expr = target, Cases = cases, ElseBody = defBody };
		}

		E2Stmt ParseFuncDef()
		{
			int line = Cur.Line;
			pos++; // function
			var fn = new E2FuncDef { ReturnType = E2Type.Void, SelfType = E2Type.Void };

			// Forms: function name(...), function number name(...), function vector entity:name(...)
			var first = Expect( E2TokKind.Ident, "Expected function name or return type" ).Text;
			if ( Cur.Kind == E2TokKind.LParen )
			{
				fn.Name = first;
			}
			else if ( Cur.Kind == E2TokKind.Colon )
			{
				pos++;
				fn.SelfType = E2Val.ParseTypeName( first );
				fn.Name = Expect( E2TokKind.Ident, "Expected method name" ).Text;
			}
			else
			{
				fn.ReturnType = E2Val.ParseTypeName( first );
				var second = Expect( E2TokKind.Ident, "Expected function name" ).Text;
				if ( Match( E2TokKind.Colon ) )
				{
					fn.SelfType = E2Val.ParseTypeName( second );
					fn.Name = Expect( E2TokKind.Ident, "Expected method name" ).Text;
				}
				else
				{
					fn.Name = second;
				}
			}

			Expect( E2TokKind.LParen, "Expected '(' in function definition" );
			if ( Cur.Kind != E2TokKind.RParen )
			{
				do
				{
					var pName = Expect( E2TokKind.Ident, "Expected parameter name" ).Text;
					var pType = E2Type.Number;
					if ( Match( E2TokKind.Colon ) )
						pType = E2Val.ParseTypeName( Expect( E2TokKind.Ident, "Expected parameter type" ).Text );
					fn.Params.Add( new E2PortDecl( pName, pType ) );
				} while ( Match( E2TokKind.Comma ) );
			}
			Expect( E2TokKind.RParen, "Expected ')' after parameters" );
			fn.Body = ParseBracedBlock();
			prog.Functions[fn.Name] = fn;
			return new E2Stmt { Kind = "funcdef", Line = line, Func = fn };
		}

		E2Expr ParseExpr() => ParseAssign();

		E2Expr ParseAssign()
		{
			bool isLocal = false;
			if ( Cur.Kind == E2TokKind.Ident && Cur.Text == "local" ) { isLocal = true; pos++; }
			var left = ParseTernary();
			if ( isLocal ) left.IsLocal = true;

			if ( Cur.Kind == E2TokKind.Assign || Cur.Kind == E2TokKind.PlusAssign || Cur.Kind == E2TokKind.MinusAssign ||
				Cur.Kind == E2TokKind.StarAssign || Cur.Kind == E2TokKind.SlashAssign || Cur.Kind == E2TokKind.PercentAssign )
			{
				var op = toks[pos++];
				var right = ParseAssign();
				return new E2Expr { Kind = "assign", Line = op.Line, Op = op.Text, Left = left, Right = right, IsLocal = isLocal };
			}
			return left;
		}

		E2Expr ParseTernary()
		{
			var cond = ParseOr();
			if ( Match( E2TokKind.Elvis ) )
			{
				var fallback = ParseTernary();
				return new E2Expr { Kind = "binary", Line = cond.Line, Op = "?:", Left = cond, Right = fallback };
			}
			if ( Match( E2TokKind.Question ) )
			{
				var t = ParseExpr();
				Expect( E2TokKind.Colon, "Expected ':' in ternary expression" );
				var f = ParseTernary();
				return new E2Expr { Kind = "ternary", Line = cond.Line, Left = cond, Right = t, Third = f };
			}
			return cond;
		}

		E2Expr ParseOr()
		{
			var left = ParseAnd();
			while ( Cur.Kind == E2TokKind.Or || Cur.Kind == E2TokKind.BitOr )
			{
				var op = toks[pos++];
				left = new E2Expr { Kind = "binary", Line = op.Line, Op = op.Text, Left = left, Right = ParseAnd() };
			}
			return left;
		}

		E2Expr ParseAnd()
		{
			var left = ParseEquality();
			while ( Cur.Kind == E2TokKind.And || Cur.Kind == E2TokKind.BitAnd || Cur.Kind == E2TokKind.BitXor )
			{
				var op = toks[pos++];
				left = new E2Expr { Kind = "binary", Line = op.Line, Op = op.Text, Left = left, Right = ParseEquality() };
			}
			return left;
		}

		E2Expr ParseEquality()
		{
			var left = ParseCompare();
			while ( Cur.Kind == E2TokKind.Eq || Cur.Kind == E2TokKind.NotEq )
			{
				var op = toks[pos++];
				left = new E2Expr { Kind = "binary", Line = op.Line, Op = op.Text, Left = left, Right = ParseCompare() };
			}
			return left;
		}

		E2Expr ParseCompare()
		{
			var left = ParseShift();
			while ( Cur.Kind == E2TokKind.Lt || Cur.Kind == E2TokKind.Le || Cur.Kind == E2TokKind.Gt || Cur.Kind == E2TokKind.Ge )
			{
				var op = toks[pos++];
				left = new E2Expr { Kind = "binary", Line = op.Line, Op = op.Text, Left = left, Right = ParseShift() };
			}
			return left;
		}

		E2Expr ParseShift()
		{
			var left = ParseAdd();
			while ( Cur.Kind == E2TokKind.Shl || Cur.Kind == E2TokKind.Shr )
			{
				var op = toks[pos++];
				left = new E2Expr { Kind = "binary", Line = op.Line, Op = op.Text, Left = left, Right = ParseAdd() };
			}
			return left;
		}

		E2Expr ParseAdd()
		{
			var left = ParseMul();
			while ( Cur.Kind == E2TokKind.Plus || Cur.Kind == E2TokKind.Minus )
			{
				var op = toks[pos++];
				left = new E2Expr { Kind = "binary", Line = op.Line, Op = op.Text, Left = left, Right = ParseMul() };
			}
			return left;
		}

		E2Expr ParseMul()
		{
			var left = ParsePow();
			while ( Cur.Kind == E2TokKind.Star || Cur.Kind == E2TokKind.Slash || Cur.Kind == E2TokKind.Percent )
			{
				var op = toks[pos++];
				left = new E2Expr { Kind = "binary", Line = op.Line, Op = op.Text, Left = left, Right = ParsePow() };
			}
			return left;
		}

		E2Expr ParsePow()
		{
			var left = ParseUnary();
			if ( Cur.Kind == E2TokKind.Caret )
			{
				var op = toks[pos++];
				return new E2Expr { Kind = "binary", Line = op.Line, Op = "^", Left = left, Right = ParsePow() };
			}
			return left;
		}

		E2Expr ParseUnary()
		{
			if ( Cur.Kind == E2TokKind.Minus || Cur.Kind == E2TokKind.Bang || Cur.Kind == E2TokKind.Tilde ||
				Cur.Kind == E2TokKind.Dollar || Cur.Kind == E2TokKind.Arrow )
			{
				var op = toks[pos++];
				return new E2Expr { Kind = "unary", Line = op.Line, Op = op.Text, Left = ParseUnary() };
			}
			return ParsePostfix();
		}

		E2Expr ParsePostfix()
		{
			var expr = ParsePrimary();
			while ( true )
			{
				if ( Match( E2TokKind.Colon ) )
				{
					var name = Expect( E2TokKind.Ident, "Expected method name after ':'" );
					Expect( E2TokKind.LParen, $"Expected '(' after :{name.Text}" );
					var args = ParseArgList();
					expr = new E2Expr { Kind = "method", Line = name.Line, Str = name.Text, Left = expr, Args = args };
				}
				else if ( Match( E2TokKind.LBracket ) )
				{
					int line = Cur.Line;
					var idx = ParseExpr();
					var idxType = E2Type.Void;
					if ( Match( E2TokKind.Comma ) )
						idxType = E2Val.ParseTypeName( Expect( E2TokKind.Ident, "Expected index type" ).Text );
					Expect( E2TokKind.RBracket, "Expected ']'" );
					expr = new E2Expr { Kind = "index", Line = line, Left = expr, Right = idx, IndexType = idxType };
				}
				else if ( Cur.Kind == E2TokKind.PlusPlus || Cur.Kind == E2TokKind.MinusMinus )
				{
					var op = toks[pos++];
					expr = new E2Expr { Kind = "postinc", Line = op.Line, Op = op.Text, Left = expr };
				}
				else break;
			}
			return expr;
		}

		List<E2Expr> ParseArgList()
		{
			var args = new List<E2Expr>();
			SkipNewlines();
			if ( Cur.Kind != E2TokKind.RParen )
			{
				do
				{
					SkipNewlines();
					args.Add( ParseExpr() );
					SkipNewlines();
				} while ( Match( E2TokKind.Comma ) );
			}
			Expect( E2TokKind.RParen, "Expected ')'" );
			return args;
		}

		E2Expr ParsePrimary()
		{
			var t = Cur;
			if ( t.Kind == E2TokKind.Number ) { pos++; return new E2Expr { Kind = "num", Line = t.Line, Num = t.Num }; }
			if ( t.Kind == E2TokKind.String ) { pos++; return new E2Expr { Kind = "str", Line = t.Line, Str = t.Text }; }
			if ( t.Kind == E2TokKind.LParen )
			{
				pos++;
				var inner = ParseExpr();
				Expect( E2TokKind.RParen, "Expected ')'" );
				return inner;
			}
			if ( t.Kind == E2TokKind.Ident )
			{
				pos++;
				if ( Cur.Kind == E2TokKind.LParen )
				{
					pos++;
					return new E2Expr { Kind = "call", Line = t.Line, Str = t.Text, Args = ParseArgList() };
				}
				return new E2Expr { Kind = "var", Line = t.Line, Str = t.Text };
			}
			throw new Exception( $"Line {t.Line}: Unexpected token '{t.Text}'" );
		}
	}
}
