using System.Globalization;

namespace LogicLab.Core.Electronics.Programming;

/// <summary>
/// Compiles the chip's BASIC-like language to stack-machine bytecode. One statement per line (or several separated
/// by ':'); a line may start with a label ("loop:"). Errors are collected per line so one typo does not hide the rest.
/// </summary>
internal sealed class ProgramCompiler
{
    private enum Kind { Number, Name, Symbol, Newline, End }

    private sealed record Token(Kind Kind, string Text, int Value, int Line, int Column)
    {
        public bool Is(string text) => Kind is Kind.Name or Kind.Symbol && Text == text;
    }

    private sealed class CompileException(Token at, string message) : Exception(message)
    {
        public Token At { get; } = at;
    }

    internal static readonly HashSet<string> Keywords =
    [
        "let", "high", "low", "toggle", "input", "pullup", "output", "wait", "waitus", "pwm", "if", "then", "else",
        "elseif", "end", "while", "wend", "do", "loop", "until", "for", "to", "step", "next", "break", "goto", "gosub",
        "call", "return", "sub", "halt", "const", "table", "rem", "and", "or", "not", "mod",
        "adc", "random", "abs", "min", "max", "millis",
    ];

    private readonly string source;
    private readonly List<Token> tokens = [];
    private readonly List<Instruction> code = [];
    private readonly List<string> variables = [];
    private readonly Dictionary<string, int> variableSlots = [];
    private readonly Dictionary<string, int> constants = [];
    private readonly Dictionary<string, int> tableSlots = [];
    private readonly List<int[]> tables = [];
    private readonly Dictionary<string, (int Address, int Line)> labels = [];
    private readonly List<(int Instruction, Token Name)> labelUses = [];
    private readonly Stack<List<int>> breaks = new();
    private readonly List<CompileError> errors = [];
    private int position;
    private int hiddenCount;
    private bool inSub;

    public ProgramCompiler(string source) => this.source = source ?? "";

    public ChipProgram Compile()
    {
        Tokenize();
        ParseBlock(_ => false, opener: null);
        Emit(OpCode.Halt, 0, LastLine);

        for (int i = 0; i < labelUses.Count; i++)
        {
            var (at, name) = labelUses[i];
            if (labels.TryGetValue(name.Text, out var target))
                code[at] = code[at] with { A = target.Address };
            else
                errors.Add(new(name.Line, name.Column, $"There is no label called '{name.Text}'."));
        }

        errors.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Column.CompareTo(b.Column));
        return new ChipProgram(source, code, variables, tables, errors);
    }

    private int LastLine => tokens.Count > 0 ? tokens[^1].Line : 1;

    // ---- Lexer ------------------------------------------------------------------------------

    private void Tokenize()
    {
        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int ln = 0; ln < lines.Length; ln++)
        {
            string text = lines[ln];
            int line = ln + 1;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                int column = i + 1;
                if (char.IsWhiteSpace(c))
                {
                    i++;
                }
                else if (c == '\'' || (c == '/' && i + 1 < text.Length && text[i + 1] == '/'))
                {
                    break;
                }
                else if (char.IsDigit(c))
                {
                    int start = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    string literal = text[start..i].Replace("_", "");
                    if (!TryNumber(literal, out int value))
                    {
                        errors.Add(new(line, column, $"'{text[start..i]}' is not a number. Write numbers like 42, 0x2A or 0b101010."));
                        value = 0;
                    }
                    tokens.Add(new(Kind.Number, literal, value, line, column));
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    string word = text[start..i].ToLowerInvariant();
                    if (word == "rem") break;
                    tokens.Add(new(Kind.Name, word, 0, line, column));
                }
                else
                {
                    string two = i + 1 < text.Length ? text.Substring(i, 2) : "";
                    if (two is "<=" or ">=" or "<>" or "!=" or "==" or "<<" or ">>")
                    {
                        tokens.Add(new(Kind.Symbol, two, 0, line, column));
                        i += 2;
                    }
                    else if ("+-*/%=<>&|^~(),:".Contains(c))
                    {
                        tokens.Add(new(Kind.Symbol, c.ToString(), 0, line, column));
                        i++;
                    }
                    else
                    {
                        errors.Add(new(line, column, $"Unexpected character '{c}'."));
                        i++;
                    }
                }
            }
            tokens.Add(new(Kind.Newline, "", 0, line, text.Length + 1));
        }
        tokens.Add(new(Kind.End, "", 0, lines.Length, 1));
    }

    private static bool TryNumber(string literal, out int value)
    {
        value = 0;
        try
        {
            if (literal.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                value = unchecked((int)Convert.ToUInt32(literal[2..], 16));
            else if (literal.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
                value = unchecked((int)Convert.ToUInt32(literal[2..], 2));
            else if (long.TryParse(literal, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v <= uint.MaxValue)
                value = unchecked((int)v);
            else
                return false;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return false;
        }
    }

    // ---- Token helpers ----------------------------------------------------------------------

    private Token Peek(int ahead = 0) => tokens[Math.Min(position + ahead, tokens.Count - 1)];

    private Token Next() => tokens[Math.Min(position++, tokens.Count - 1)];

    private bool Accept(string text)
    {
        if (!Peek().Is(text)) return false;
        position++;
        return true;
    }

    private Token Expect(string text, string message)
    {
        if (!Peek().Is(text)) throw new CompileException(Peek(), message);
        return Next();
    }

    private bool AtStatementEnd => Peek().Kind is Kind.Newline or Kind.End || Peek().Is(":");

    private void EndStatement()
    {
        if (!AtStatementEnd)
            throw new CompileException(Peek(), $"Unexpected '{Describe(Peek())}' here. Put one statement per line (or separate them with ':').");
    }

    private static string Describe(Token t) => t.Kind switch
    {
        Kind.Newline => "end of line",
        Kind.End => "end of program",
        _ => t.Text,
    };

    private void SkipLine()
    {
        while (Peek().Kind is not (Kind.Newline or Kind.End)) position++;
    }

    // ---- Code generation --------------------------------------------------------------------

    private int Emit(OpCode op, int a, int line)
    {
        code.Add(new Instruction(op, a, line));
        return code.Count - 1;
    }

    private void Patch(int at, int target) => code[at] = code[at] with { A = target };

    private int Variable(string name)
    {
        if (!variableSlots.TryGetValue(name, out int slot))
        {
            slot = variables.Count;
            variableSlots[name] = slot;
            variables.Add(name);
        }
        return slot;
    }

    private int HiddenVariable(string purpose) => Variable($"({purpose} {++hiddenCount})");

    private void UseLabel(OpCode op, Token name)
    {
        if (name.Kind != Kind.Name) throw new CompileException(name, "Expected a label name.");
        labelUses.Add((Emit(op, -1, name.Line), name));
    }

    private void DefineLabel(Token name)
    {
        if (labels.TryGetValue(name.Text, out var existing))
            throw new CompileException(name, $"The label '{name.Text}' is already used on line {existing.Line}.");
        if (IsReserved(name.Text))
            throw new CompileException(name, $"'{name.Text}' is a reserved word and cannot be a label.");
        labels[name.Text] = (code.Count, name.Line);
    }

    private static bool IsReserved(string word) =>
        Keywords.Contains(word) || ChipIo.PinIndex(word) >= 0 || ChipIo.PortIndex(word) >= 0;

    // ---- Statements -------------------------------------------------------------------------

    /// <summary>Parses statements until <paramref name="stop"/> matches the next token (left unconsumed) or the program ends.</summary>
    private void ParseBlock(Func<Token, bool> stop, Token? opener)
    {
        while (true)
        {
            while (Peek().Kind == Kind.Newline || Peek().Is(":")) position++;
            var token = Peek();
            if (token.Kind == Kind.End)
            {
                if (opener is not null)
                    errors.Add(new(opener.Line, opener.Column, $"'{opener.Text}' on line {opener.Line} is never closed. Add {Closer(opener.Text)}."));
                return;
            }
            if (stop(token)) return;

            int startLine = token.Line;
            try
            {
                // "name:" at the start of a statement is a label.
                if (token.Kind == Kind.Name && Peek(1).Is(":") && !Keywords.Contains(token.Text))
                {
                    position += 2;
                    DefineLabel(token);
                    continue;
                }
                ParseStatement();
                EndStatement();
            }
            catch (CompileException ex)
            {
                errors.Add(new(ex.At.Line, ex.At.Column, ex.Message));
                // Resume on the next line (not the error token's line, which might be a later one).
                while (Peek().Kind != Kind.End && Peek().Line <= Math.Max(startLine, ex.At.Line) && Peek().Kind != Kind.Newline) position++;
                if (Peek().Kind == Kind.Newline) position++;
            }
        }
    }

    private static string Closer(string opener) => opener switch
    {
        "if" => "'end if'",
        "while" => "'wend' (or 'end while')",
        "do" => "'loop'",
        "for" => "'next'",
        "sub" => "'end sub'",
        _ => "its closing line",
    };

    private bool IsEnd(Token t, string what) => t.Is("end") && Peek(1).Is(what);

    private void ParseStatement()
    {
        var token = Next();
        int line = token.Line;
        if (token.Kind != Kind.Name)
            throw new CompileException(token, $"A statement can't start with '{Describe(token)}'.");

        switch (token.Text)
        {
            case "let":
                ParseAssignment(Next());
                break;

            case "high":
            case "low":
            case "toggle":
            {
                int pin = ExpectPin(token.Text);
                Emit(token.Text switch { "high" => OpCode.High, "low" => OpCode.Low, _ => OpCode.Toggle }, pin, line);
                break;
            }

            case "input":
            case "pullup":
            case "output":
            {
                var target = Next();
                int pin = ChipIo.PinIndex(target.Text), port = ChipIo.PortIndex(target.Text);
                if (target.Kind != Kind.Name || (pin < 0 && port < 0))
                    throw new CompileException(target, $"'{token.Text}' needs a pin (like PA0) or a port (PA, PB, PD).");
                var op = (token.Text, pin >= 0) switch
                {
                    ("input", true) => OpCode.InputPin,
                    ("pullup", true) => OpCode.PullupPin,
                    ("output", true) => OpCode.OutputPin,
                    ("input", false) => OpCode.InputPort,
                    ("pullup", false) => OpCode.PullupPort,
                    _ => OpCode.OutputPort,
                };
                Emit(op, pin >= 0 ? pin : port, line);
                break;
            }

            case "wait":
            case "waitus":
            case "pwm":
                EmitExpression(ParseExpression());
                Emit(token.Text switch { "wait" => OpCode.Wait, "waitus" => OpCode.WaitUs, _ => OpCode.Pwm }, 0, line);
                break;

            case "if":
                ParseIf(token);
                break;

            case "while":
            {
                int top = code.Count;
                EmitExpression(ParseExpression());
                int exit = Emit(OpCode.JumpIfZero, -1, line);
                breaks.Push([]);
                ParseBlock(t => t.Is("wend") || IsEnd(t, "while"), token);
                if (!Accept("wend") && Accept("end")) Next();
                Emit(OpCode.Jump, top, line);
                Patch(exit, code.Count);
                foreach (int b in breaks.Pop()) Patch(b, code.Count);
                break;
            }

            case "do":
            {
                int top = code.Count;
                breaks.Push([]);
                ParseBlock(t => t.Is("loop"), token);
                var loopToken = Peek();
                if (Accept("loop"))
                {
                    if (Accept("until"))
                    {
                        EmitExpression(ParseExpression());
                        Emit(OpCode.JumpIfZero, top, loopToken.Line);
                    }
                    else if (Accept("while"))
                    {
                        EmitExpression(ParseExpression());
                        Emit(OpCode.Not, 0, loopToken.Line);
                        Emit(OpCode.JumpIfZero, top, loopToken.Line);
                    }
                    else
                    {
                        Emit(OpCode.Jump, top, loopToken.Line);
                    }
                }
                foreach (int b in breaks.Pop()) Patch(b, code.Count);
                break;
            }

            case "for":
                ParseFor(token);
                break;

            case "break":
                if (breaks.Count == 0) throw new CompileException(token, "'break' only works inside a loop (for, while or do).");
                breaks.Peek().Add(Emit(OpCode.Jump, -1, line));
                break;

            case "goto":
                UseLabel(OpCode.Jump, Next());
                break;

            case "gosub":
            case "call":
                UseLabel(OpCode.Call, Next());
                break;

            case "return":
                Emit(OpCode.Return, 0, line);
                break;

            case "sub":
                ParseSub(token);
                break;

            case "halt":
                Emit(OpCode.Halt, 0, line);
                break;

            case "end":
                if (!AtStatementEnd)
                    throw new CompileException(Peek(), $"'end {Peek().Text}' without a matching '{Peek().Text}'.");
                Emit(OpCode.Halt, 0, line);
                break;

            case "const":
            {
                var name = ExpectNewName("const");
                Expect("=", "Write const NAME = value.");
                var expr = ParseExpression();
                constants[name.Text] = Fold(expr) ?? throw new CompileException(name, "A const value must be worked out from numbers and other consts only.");
                break;
            }

            case "table":
            {
                var name = ExpectNewName("table");
                Expect("=", "Write table NAME = value, value, ...");
                var values = new List<int>();
                do
                {
                    while (Peek().Kind == Kind.Newline) position++; // a trailing comma continues on the next line
                    var value = Peek();
                    values.Add(Fold(ParseExpression()) ?? throw new CompileException(value, "Table values must be numbers or consts."));
                }
                while (Accept(","));
                tableSlots[name.Text] = tables.Count;
                tables.Add([.. values]);
                break;
            }

            case "then" or "else" or "elseif" or "wend" or "loop" or "next" or "until" or "to" or "step":
                if (Peek().Is(":"))
                    throw new CompileException(token, $"'{token.Text}' is a reserved word and cannot be a label.");
                throw new CompileException(token, $"'{token.Text}' here doesn't belong to any open block.");

            default:
                if (Peek().Is("="))
                {
                    ParseAssignment(token);
                    break;
                }
                throw new CompileException(token, labels.ContainsKey(token.Text) || Peek().Kind is Kind.Newline or Kind.End
                    ? $"Unknown statement '{token.Text}'. To run a sub write 'gosub {token.Text}'; a label needs a colon: '{token.Text}:'."
                    : $"Unknown statement '{token.Text}'.");
        }
    }

    private Token ExpectNewName(string what)
    {
        var name = Next();
        if (name.Kind != Kind.Name || IsReserved(name.Text))
            throw new CompileException(name, $"'{what}' needs a name that isn't a reserved word or pin.");
        if (constants.ContainsKey(name.Text) || tableSlots.ContainsKey(name.Text))
            throw new CompileException(name, $"'{name.Text}' is already defined.");
        return name;
    }

    private int ExpectPin(string statement)
    {
        var target = Next();
        int pin = ChipIo.PinIndex(target.Text);
        if (target.Kind != Kind.Name || pin < 0)
            throw new CompileException(target, $"'{statement}' needs a pin name such as PA0, PB2 or PD0.");
        return pin;
    }

    private void ParseAssignment(Token target)
    {
        if (target.Kind != Kind.Name) throw new CompileException(target, "Expected a variable, pin or port to assign to.");
        Expect("=", $"Expected '=' after '{target.Text}'.");
        var value = ParseExpression();
        EmitExpression(value);

        int pin = ChipIo.PinIndex(target.Text), port = ChipIo.PortIndex(target.Text);
        if (pin >= 0) Emit(OpCode.WritePin, pin, target.Line);
        else if (port >= 0) Emit(OpCode.WritePort, port, target.Line);
        else if (constants.ContainsKey(target.Text) || tableSlots.ContainsKey(target.Text))
            throw new CompileException(target, $"'{target.Text}' is a constant and can't be changed.");
        else if (Keywords.Contains(target.Text))
            throw new CompileException(target, $"'{target.Text}' is a reserved word and can't be a variable name.");
        else Emit(OpCode.Store, Variable(target.Text), target.Line);
    }

    private void ParseIf(Token ifToken)
    {
        EmitExpression(ParseExpression());
        Expect("then", "Expected 'then' after the condition.");
        int skip = Emit(OpCode.JumpIfZero, -1, ifToken.Line);

        if (!AtStatementEnd)
        {
            // Single-line form: if x > 3 then x = 0
            ParseStatement();
            Patch(skip, code.Count);
            return;
        }

        var ends = new List<int>();
        while (true)
        {
            ParseBlock(t => t.Is("elseif") || t.Is("else") || IsEnd(t, "if"), ifToken);
            var t = Peek();
            if (t.Is("elseif"))
            {
                position++;
                ends.Add(Emit(OpCode.Jump, -1, t.Line));
                Patch(skip, code.Count);
                EmitExpression(ParseExpression());
                Expect("then", "Expected 'then' after the condition.");
                skip = Emit(OpCode.JumpIfZero, -1, t.Line);
                continue;
            }
            if (t.Is("else"))
            {
                position++;
                ends.Add(Emit(OpCode.Jump, -1, t.Line));
                Patch(skip, code.Count);
                skip = -1;
                ParseBlock(x => IsEnd(x, "if"), ifToken);
            }
            if (IsEnd(Peek(), "if")) position += 2;
            break;
        }
        if (skip >= 0) Patch(skip, code.Count);
        foreach (int e in ends) Patch(e, code.Count);
    }

    private void ParseFor(Token forToken)
    {
        int line = forToken.Line;
        var name = Next();
        if (name.Kind != Kind.Name || IsReserved(name.Text) || constants.ContainsKey(name.Text))
            throw new CompileException(name, "'for' needs a variable name: for i = 1 to 10");
        int counter = Variable(name.Text);
        Expect("=", "Write for i = first to last.");
        EmitExpression(ParseExpression());
        Emit(OpCode.Store, counter, line);
        Expect("to", "Expected 'to' (for i = first to last).");
        int end = HiddenVariable("end");
        EmitExpression(ParseExpression());
        Emit(OpCode.Store, end, line);
        int step = HiddenVariable("step");
        if (Accept("step")) EmitExpression(ParseExpression());
        else Emit(OpCode.Push, 1, line);
        Emit(OpCode.Store, step, line);

        int top = Emit(OpCode.Load, counter, line);
        Emit(OpCode.Load, end, line);
        Emit(OpCode.Load, step, line);
        Emit(OpCode.ForCheck, 0, line);
        int exit = Emit(OpCode.JumpIfZero, -1, line);

        breaks.Push([]);
        ParseBlock(t => t.Is("next"), forToken);
        var nextToken = Peek();
        if (Accept("next") && Peek().Kind == Kind.Name)
        {
            var named = Next();
            if (named.Text != name.Text)
                throw new CompileException(named, $"'next {named.Text}' doesn't match 'for {name.Text}' on line {line}.");
        }
        int nextLine = nextToken.Line;
        Emit(OpCode.Load, counter, nextLine);
        Emit(OpCode.Load, step, nextLine);
        Emit(OpCode.Add, 0, nextLine);
        Emit(OpCode.Store, counter, nextLine);
        Emit(OpCode.Jump, top, nextLine);
        Patch(exit, code.Count);
        foreach (int b in breaks.Pop()) Patch(b, code.Count);
    }

    private void ParseSub(Token subToken)
    {
        if (inSub || breaks.Count > 0)
            throw new CompileException(subToken, "A sub can't be defined inside another block.");
        var name = Next();
        if (name.Kind != Kind.Name) throw new CompileException(name, "Expected a name: sub blink");
        // Execution must not fall into the sub's body: jump over it.
        int skip = Emit(OpCode.Jump, -1, subToken.Line);
        DefineLabel(name);
        inSub = true;
        try
        {
            ParseBlock(t => IsEnd(t, "sub"), subToken);
        }
        finally
        {
            inSub = false;
        }
        var end = Peek();
        if (IsEnd(end, "sub")) position += 2;
        Emit(OpCode.Return, 0, end.Line);
        Patch(skip, code.Count);
    }

    // ---- Expressions ------------------------------------------------------------------------

    private abstract record Expr(Token At);
    private sealed record Num(Token At, int Value) : Expr(At);
    private sealed record Load(Token At, OpCode Op, int Slot) : Expr(At);
    private sealed record TableRead(Token At, int Table, Expr Index) : Expr(At);
    private sealed record Call(Token At, OpCode Op, Expr[] Args) : Expr(At);
    private sealed record Unary(Token At, OpCode Op, Expr Operand) : Expr(At);
    private sealed record Binary(Token At, OpCode Op, Expr Left, Expr Right) : Expr(At);

    private Expr ParseExpression() => ParseBinary(0);

    private static readonly (string Text, OpCode Op)[][] Levels =
    [
        [("or", OpCode.Or)],
        [("and", OpCode.And)],
        [("=", OpCode.Eq), ("==", OpCode.Eq), ("<>", OpCode.Ne), ("!=", OpCode.Ne), ("<", OpCode.Lt), (">", OpCode.Gt), ("<=", OpCode.Le), (">=", OpCode.Ge)],
        [("|", OpCode.BitOr)],
        [("^", OpCode.BitXor)],
        [("&", OpCode.BitAnd)],
        [("<<", OpCode.Shl), (">>", OpCode.Shr)],
        [("+", OpCode.Add), ("-", OpCode.Sub)],
        [("*", OpCode.Mul), ("/", OpCode.Div), ("%", OpCode.Mod), ("mod", OpCode.Mod)],
    ];

    private Expr ParseBinary(int level)
    {
        if (level == Levels.Length) return ParseUnary();
        if (level == 2 && Peek().Is("not")) // 'not' binds looser than comparisons: not a = b means not (a = b)
        {
            var op = Next();
            return new Unary(op, OpCode.Not, ParseBinary(2));
        }
        var left = ParseBinary(level + 1);
        while (true)
        {
            var token = Peek();
            var match = Array.Find(Levels[level], l => token.Is(l.Text));
            if (match.Text is null) return left;
            position++;
            left = new Binary(token, match.Op, left, ParseBinary(level + 1));
            if (level == 2) return left; // comparisons don't chain
        }
    }

    private Expr ParseUnary()
    {
        var token = Peek();
        if (Accept("-")) return new Unary(token, OpCode.Neg, ParseUnary());
        if (Accept("+")) return ParseUnary();
        if (Accept("~")) return new Unary(token, OpCode.BitNot, ParseUnary());
        if (Accept("not")) return new Unary(token, OpCode.Not, ParseUnary());
        return ParsePrimary();
    }

    private Expr ParsePrimary()
    {
        var token = Next();
        switch (token.Kind)
        {
            case Kind.Number:
                return new Num(token, token.Value);
            case Kind.Symbol when token.Text == "(":
            {
                var inner = ParseExpression();
                Expect(")", "Missing ')'.");
                return inner;
            }
            case Kind.Name:
                break;
            default:
                throw new CompileException(token, $"Expected a value but found '{Describe(token)}'.");
        }

        string name = token.Text;
        switch (name)
        {
            case "adc": return new Call(token, OpCode.Adc, Arguments(token, 1));
            case "random": return new Call(token, OpCode.Random, Arguments(token, 1));
            case "abs": return new Call(token, OpCode.Abs, Arguments(token, 1));
            case "min": return new Call(token, OpCode.Min, Arguments(token, 2));
            case "max": return new Call(token, OpCode.Max, Arguments(token, 2));
            case "millis": return new Call(token, OpCode.Millis, Arguments(token, 0));
        }
        if (ChipIo.PinIndex(name) is var pin and >= 0) return new Load(token, OpCode.ReadPin, pin);
        if (ChipIo.PortIndex(name) is var port and >= 0) return new Load(token, OpCode.ReadPort, port);
        if (constants.TryGetValue(name, out int constant)) return new Num(token, constant);
        if (tableSlots.TryGetValue(name, out int table))
        {
            Expect("(", $"Read a table entry with {name}(index).");
            var index = ParseExpression();
            Expect(")", "Missing ')'.");
            return new TableRead(token, table, index);
        }
        if (Keywords.Contains(name)) throw new CompileException(token, $"'{name}' can't be used as a value here.");
        return new Load(token, OpCode.Load, Variable(name));
    }

    private Expr[] Arguments(Token function, int count)
    {
        Expect("(", $"'{function.Text}' needs brackets: {function.Text}({string.Join(", ", Enumerable.Repeat("…", count))}).");
        var args = new List<Expr>();
        if (!Peek().Is(")"))
        {
            do args.Add(ParseExpression());
            while (Accept(","));
        }
        Expect(")", "Missing ')'.");
        if (args.Count != count)
            throw new CompileException(function, $"'{function.Text}' takes {count} value{(count == 1 ? "" : "s")}, not {args.Count}.");
        return [.. args];
    }

    /// <summary>The value of an expression made only of numbers and consts, or null.</summary>
    private static int? Fold(Expr expr) => expr switch
    {
        Num n => n.Value,
        Unary { Op: var op } u when Fold(u.Operand) is int v => op switch
        {
            OpCode.Neg => unchecked(-v),
            OpCode.BitNot => ~v,
            _ => v == 0 ? 1 : 0,
        },
        Binary b when Fold(b.Left) is int l && Fold(b.Right) is int r && !(b.Op is OpCode.Div or OpCode.Mod && r == 0) =>
            ChipCpu.Apply(b.Op, l, r),
        _ => null,
    };

    private void EmitExpression(Expr expr)
    {
        if (Fold(expr) is int constant)
        {
            Emit(OpCode.Push, constant, expr.At.Line);
            return;
        }
        switch (expr)
        {
            case Load l:
                Emit(l.Op, l.Slot, l.At.Line);
                break;
            case TableRead t:
                EmitExpression(t.Index);
                Emit(OpCode.LoadTable, t.Table, t.At.Line);
                break;
            case Call c:
                foreach (var a in c.Args) EmitExpression(a);
                Emit(c.Op, 0, c.At.Line);
                break;
            case Unary u:
                EmitExpression(u.Operand);
                Emit(u.Op, 0, u.At.Line);
                break;
            case Binary b:
                EmitExpression(b.Left);
                EmitExpression(b.Right);
                Emit(b.Op, 0, b.At.Line);
                break;
        }
    }
}
