// cs-syntax: the members of C# files read from their syntax trees (Roslyn, no references) as JSON on stdout.
//   dotnet CsSyntax.dll <file.cs>...        dotnet CsSyntax.dll --list <file with one path per line>
// Per file: {file, types [{name, kind, start, end, statics, fields}], members [{kind, cls, type, name, isStatic, params,
// paramInfo [{name, type, isOut, isRef}], sig, start, end, bodyStart, bodyEnd, hash, calls [{q, name, line, args}],
// unresolved [{kind, text, root, roots, name, line, args}], writes [{kind, target, root, roots, bare, line}],
// locals {name: initializer}, bindings [{name, roots, isRef}]}]}.
// Lines are 1-based. sig: the parameter types. statics: static/const fields and properties; fields: instance fields and properties.
// writes: assignments (= += ...), ++ / --, call-site out/ref args (non-declaration, non-discard), calls that mutate a
// receiver (Changing methods on '.' or '?.'), and CopyTo targeting its first destination argument; bare is true only when
// the target is a single identifier on assign/incdec/arg:out/arg:ref.
// bindings: syntax-extracted alias bindings from locals, foreach, pattern variables, out var, and simple/tuple assignments.
// hash: the body (block, expression body or accessors) as its tokens, each as written (a string's text with its spaces), and
// its comments with every run of white space made one space — white space between tokens does not count; SHA-256, 16 hex.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class Program
{
    static int Main(string[] args)
    {
        var files = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--list" && i + 1 < args.Length) files.AddRange(File.ReadAllLines(args[++i]).Select(l => l.Trim()).Where(l => l.Length > 0));
            else files.Add(args[i]);
        }
        if (files.Count == 0) { Console.Error.WriteLine("usage: CsSyntax <file.cs>... | --list <file>"); return 2; }
        var parsed = new List<(string file, string text, SyntaxNode root, string error)>();
        var projectMethods = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in files)
        {
            try
            {
                var text = File.ReadAllText(f);
                var root = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest)).GetRoot();
                foreach (var md in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
                    projectMethods.Add(md.Identifier.Text);
                parsed.Add((f, text, root, null));
            }
            catch (Exception e)
            {
                parsed.Add((f, null, null, e.Message));
            }
        }
        var outFiles = new List<object>();
        foreach (var item in parsed) outFiles.Add(ReadFile(item.file, item.text, item.root, item.error, projectMethods));
        var opts = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        stdout.Write(JsonSerializer.Serialize(new { files = outFiles }, opts));
        stdout.Flush();
        return 0;
    }

    static int Line(SyntaxNode n) => n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    static int EndLine(SyntaxNode n) => n.GetLocation().GetLineSpan().EndLinePosition.Line + 1;
    static readonly Regex Ws = new Regex(@"\s+");
    static string Short(SyntaxNode n) { var s = Ws.Replace(n.ToString(), " ").Trim(); return s.Length > 80 ? s.Substring(0, 80) : s; }
    static string ShortStr(string raw) { var s = Ws.Replace(raw ?? "", " ").Trim(); return s.Length > 80 ? s.Substring(0, 80) : s; }

    static string Hash(SyntaxNode body)
    {
        var sb = new StringBuilder(); const char NL = (char)10;
        foreach (var t in body.DescendantTokens(descendIntoTrivia: false))
        {
            foreach (var tr in t.LeadingTrivia.Concat(t.TrailingTrivia))
                if (tr.IsKind(SyntaxKind.SingleLineCommentTrivia) || tr.IsKind(SyntaxKind.MultiLineCommentTrivia)) sb.Append(Ws.Replace(tr.ToString(), " ").Trim()).Append(NL);
            sb.Append(t.Text).Append(NL);
        }
        var h = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(h).ToLowerInvariant().Substring(0, 16);
    }
    static bool Upper(string s) => s.Length > 0 && char.IsUpper(s[0]);

    static string TypeKind(BaseTypeDeclarationSyntax t)
    {
        switch (t)
        {
            case StructDeclarationSyntax _: return "struct";
            case EnumDeclarationSyntax _: return "enum";
            case InterfaceDeclarationSyntax _: return "interface";
            case RecordDeclarationSyntax r: return r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) ? "struct" : "class";
            default: return "class";
        }
    }

    static object ReadFile(string file, string text, SyntaxNode root, string error, HashSet<string> projectMethods)
    {
        if (error != null || root == null)
            return new { file, error = error ?? "parse failed", types = new object[0], members = new object[0] };
        var types = root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
            .Select(t => (object)new { name = t.Identifier.Text, kind = TypeKind(t), start = Line(t), end = EndLine(t), statics = MembersOf(t, true), fields = MembersOf(t, false) }).ToList();
        var members = new List<object>();
        foreach (var m in root.DescendantNodes().OfType<MemberDeclarationSyntax>())
        {
            string kind, name; SyntaxNode body; int pars = 0; ParameterListSyntax pl = null;
            switch (m)
            {
                case MethodDeclarationSyntax md: kind = "method"; name = md.Identifier.Text; body = (SyntaxNode)md.Body ?? md.ExpressionBody; pl = md.ParameterList; break;
                case ConstructorDeclarationSyntax cd: kind = "ctor"; name = cd.Identifier.Text; body = (SyntaxNode)cd.Body ?? cd.ExpressionBody; pl = cd.ParameterList; break;
                case PropertyDeclarationSyntax pd: kind = "property"; name = pd.Identifier.Text; body = (SyntaxNode)pd.ExpressionBody ?? pd.AccessorList; break;
                case OperatorDeclarationSyntax od: kind = "operator"; name = "op_" + od.OperatorToken.Text; body = (SyntaxNode)od.Body ?? od.ExpressionBody; pl = od.ParameterList; break;
                default: continue;
            }
            bool isStatic = m.Modifiers.Any(x => x.IsKind(SyntaxKind.StaticKeyword));
            if (pl != null) pars = pl.Parameters.Count;
            int req = pl == null ? 0 : pl.Parameters.Count(p => p.Default == null && !p.Modifiers.Any(x => x.IsKind(SyntaxKind.ParamsKeyword)));
            bool rest = pl != null && pl.Parameters.Any(p => p.Modifiers.Any(x => x.IsKind(SyntaxKind.ParamsKeyword)));
            var sig = pl == null ? "" : string.Join(",", pl.Parameters.Select(p => Ws.Replace(p.Type?.ToString() ?? "", "")));
            var paramInfo = pl == null
                ? new List<object>()
                : pl.Parameters.Select(p => (object)new
                {
                    name = p.Identifier.Text,
                    type = Ws.Replace(p.Type?.ToString() ?? "", ""),
                    isOut = p.Modifiers.Any(x => x.IsKind(SyntaxKind.OutKeyword)),
                    isRef = p.Modifiers.Any(x => x.IsKind(SyntaxKind.RefKeyword)),
                }).ToList();
            var owner = m.Ancestors().OfType<BaseTypeDeclarationSyntax>().ToList();
            var cls = owner.Count > 0 ? owner[0].Identifier.Text : "";
            var typePath = string.Join(".", owner.Select(o => o.Identifier.Text).Reverse());
            var calls = new List<object>();
            var unresolved = new List<object>();
            var writes = new List<object>();
            var locals = new Dictionary<string, string>();
            var bindings = new List<object>();
            if (body != null) { Walk(body, text, cls, projectMethods, calls, unresolved); Writes(body, text, cls, projectMethods, writes, locals, bindings); }
            members.Add(new
            {
                kind, cls, type = typePath, name, isStatic, @params = pars, paramInfo, req, rest, sig, start = Line(m), end = EndLine(m),
                bodyStart = body != null ? Line(body) : 0, bodyEnd = body != null ? EndLine(body) : 0,
                hash = body != null ? Hash(body) : "", calls, unresolved, writes, locals, bindings,
            });
        }
        return new { file, types, members };
    }

    static List<string> MembersOf(BaseTypeDeclarationSyntax t, bool wantStatic)
    {
        var res = new List<string>();
        foreach (var m in t.ChildNodes().OfType<MemberDeclarationSyntax>())
        {
            bool st = m.Modifiers.Any(x => x.IsKind(SyntaxKind.StaticKeyword) || x.IsKind(SyntaxKind.ConstKeyword));
            if (st != wantStatic) continue;
            if (m is FieldDeclarationSyntax f) res.AddRange(f.Declaration.Variables.Select(v => v.Identifier.Text));
            else if (m is PropertyDeclarationSyntax p) res.Add(p.Identifier.Text);
        }
        return res;
    }

    static readonly HashSet<string> Changing = new HashSet<string>
    {
        "Add", "AddRange", "Remove", "RemoveAt", "RemoveAll", "RemoveWhere", "Clear", "TryAdd", "Insert", "Take",
        "Prune", "Enqueue", "Dequeue", "Push", "Pop", "UnionWith", "ExceptWith", "Sort", "Reverse",
        "RemoveRange", "InsertRange", "IntersectWith", "SymmetricExceptWith", "TrimExcess",
        "TryRemove", "TryPop", "TryDequeue", "SetValue", "EnsureCapacity",
        "Append", "AppendLine", "AppendFormat", "AppendJoin", "Reset",
    };

    static readonly HashSet<string> FreshCopy = new HashSet<string>
    {
        "FindAll", "ToList", "ToArray", "ConvertAll", "Select", "Where",
        "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending",
        "Distinct", "Concat", "Split", "Substring", "Trim", "TrimStart", "TrimEnd",
        "Replace", "ToString", "Clone", "Copy",
        "ToLower", "ToLowerInvariant", "ToUpper", "ToUpperInvariant",
    };

    static ExpressionSyntax Unwrap(ExpressionSyntax e)
    {
        while (true)
        {
            if (e is ParenthesizedExpressionSyntax pa) { e = pa.Expression; continue; }
            if (e is PostfixUnaryExpressionSyntax pf && pf.IsKind(SyntaxKind.SuppressNullableWarningExpression)) { e = pf.Operand; continue; }
            return e;
        }
    }

    static bool IsBare(ExpressionSyntax e) => Unwrap(e) is IdentifierNameSyntax;

    static bool IsStatementPosition(SyntaxNode n)
    {
        var cur = n;
        while (cur.Parent is ConditionalAccessExpressionSyntax ca) cur = ca;
        return cur.Parent is ExpressionStatementSyntax
            || cur.Parent is ArrowExpressionClauseSyntax
            || cur.Parent is LambdaExpressionSyntax;
    }

    static bool IsChangingCall(string name, InvocationExpressionSyntax inv)
    {
        if (!Changing.Contains(name)) return false;
        if (name == "Insert" && !IsStatementPosition(inv)) return false;
        return true;
    }

    static ConditionalAccessExpressionSyntax TopConditionalOf(SyntaxNode n)
    {
        var prev = n;
        for (var cur = n.Parent; cur != null; prev = cur, cur = cur.Parent)
        {
            if (cur is ConditionalAccessExpressionSyntax ca && ca.WhenNotNull == prev)
                return ca;
        }
        return null;
    }

    static List<string> RootsOf(ExpressionSyntax e, HashSet<string> projectMethods, string currentCls = "", bool forWriteTarget = false)
    {
        var acc = new HashSet<string>();
        CollectRoots(e, acc, projectMethods, currentCls, forWriteTarget);
        return acc.ToList();
    }

    static bool IsProjectMethod(string name, HashSet<string> projectMethods) =>
        projectMethods != null && projectMethods.Contains(name);

    static void CollectRoots(ExpressionSyntax e, HashSet<string> acc, HashSet<string> projectMethods, string currentCls, bool forWriteTarget)
    {
        if (e == null) return;
        switch (e)
        {
            case ParenthesizedExpressionSyntax pa: CollectRoots(pa.Expression, acc, projectMethods, currentCls, forWriteTarget); return;
            case PostfixUnaryExpressionSyntax pf when pf.IsKind(SyntaxKind.SuppressNullableWarningExpression): CollectRoots(pf.Operand, acc, projectMethods, currentCls, forWriteTarget); return;
            case CastExpressionSyntax cast: CollectRoots(cast.Expression, acc, projectMethods, currentCls, forWriteTarget); return;
            case AwaitExpressionSyntax aw: CollectRoots(aw.Expression, acc, projectMethods, currentCls, forWriteTarget); return;
            case RefExpressionSyntax rf: CollectRoots(rf.Expression, acc, projectMethods, currentCls, forWriteTarget); return;
            case BinaryExpressionSyntax bin when bin.IsKind(SyntaxKind.AsExpression): CollectRoots(bin.Left, acc, projectMethods, currentCls, forWriteTarget); return;
            case BinaryExpressionSyntax bin when bin.IsKind(SyntaxKind.CoalesceExpression):
                CollectRoots(bin.Left, acc, projectMethods, currentCls, forWriteTarget);
                CollectRoots(bin.Right, acc, projectMethods, currentCls, forWriteTarget);
                return;
            case ConditionalExpressionSyntax cond:
                CollectRoots(cond.WhenTrue, acc, projectMethods, currentCls, forWriteTarget);
                CollectRoots(cond.WhenFalse, acc, projectMethods, currentCls, forWriteTarget);
                return;
            case SwitchExpressionSyntax sw:
                foreach (var arm in sw.Arms) CollectRoots(arm.Expression, acc, projectMethods, currentCls, forWriteTarget);
                return;
            case ObjectCreationExpressionSyntax _:
            case ImplicitObjectCreationExpressionSyntax _:
            case ArrayCreationExpressionSyntax _:
            case ImplicitArrayCreationExpressionSyntax _:
            case StackAllocArrayCreationExpressionSyntax _:
            case LiteralExpressionSyntax _:
                return;
            case InvocationExpressionSyntax inv:
                if (inv.Expression is MemberAccessExpressionSyntax ima)
                {
                    var mName = ima.Name.Identifier.Text;
                    if (FreshCopy.Contains(mName) && !IsProjectMethod(mName, projectMethods)) return;
                    CollectRoots(ima.Expression, acc, projectMethods, currentCls, forWriteTarget);
                }
                else if (inv.Expression is MemberBindingExpressionSyntax imb)
                {
                    var mName = imb.Name.Identifier.Text;
                    if (FreshCopy.Contains(mName) && !IsProjectMethod(mName, projectMethods)) return;
                    var ca = TopConditionalOf(imb);
                    if (ca != null) CollectRoots(ca.Expression, acc, projectMethods, currentCls, forWriteTarget);
                }
                else if (forWriteTarget && (inv.Expression is IdentifierNameSyntax || inv.Expression is GenericNameSyntax))
                {
                    var mName = inv.Expression is IdentifierNameSyntax iid ? iid.Identifier.Text : ((GenericNameSyntax)inv.Expression).Identifier.Text;
                    if (FreshCopy.Contains(mName) && !IsProjectMethod(mName, projectMethods)) return;
                    if (IsProjectMethod(mName, projectMethods) && !string.IsNullOrEmpty(currentCls)) acc.Add(currentCls);
                    foreach (var a in inv.ArgumentList.Arguments) CollectRoots(a.Expression, acc, projectMethods, currentCls, forWriteTarget);
                }
                return;
            case ConditionalAccessExpressionSyntax ca:
                if (ca.WhenNotNull is InvocationExpressionSyntax cinv && cinv.Expression is MemberBindingExpressionSyntax cmb
                    && FreshCopy.Contains(cmb.Name.Identifier.Text) && !IsProjectMethod(cmb.Name.Identifier.Text, projectMethods))
                    return;
                CollectRoots(ca.Expression, acc, projectMethods, currentCls, forWriteTarget);
                return;
            case MemberBindingExpressionSyntax mb:
            {
                var ca = TopConditionalOf(mb);
                if (ca != null) CollectRoots(ca.Expression, acc, projectMethods, currentCls, forWriteTarget);
                return;
            }
            case ElementBindingExpressionSyntax eb:
            {
                var ca = TopConditionalOf(eb);
                if (ca != null) CollectRoots(ca.Expression, acc, projectMethods, currentCls, forWriteTarget);
                return;
            }
            case MemberAccessExpressionSyntax ma: CollectRoots(ma.Expression, acc, projectMethods, currentCls, forWriteTarget); return;
            case ElementAccessExpressionSyntax ea: CollectRoots(ea.Expression, acc, projectMethods, currentCls, forWriteTarget); return;
            case IdentifierNameSyntax id: acc.Add(id.Identifier.Text); return;
            case ThisExpressionSyntax _: acc.Add("this"); return;
        }
    }

    static ConditionalAccessExpressionSyntax OutermostConditionalOf(SyntaxNode n)
    {
        var ca = TopConditionalOf(n);
        while (ca?.Parent is ConditionalAccessExpressionSyntax outer && outer.WhenNotNull == ca) ca = outer;
        return ca;
    }

    static string TargetText(ExpressionSyntax target, string sourceText)
    {
        var binding = target.DescendantNodesAndSelf().FirstOrDefault(n => n is MemberBindingExpressionSyntax || n is ElementBindingExpressionSyntax);
        if (binding != null)
        {
            var ca = OutermostConditionalOf(binding);
            if (ca != null && ca.SpanStart < target.SpanStart && target.Span.End >= ca.SpanStart)
                return ShortStr(sourceText.Substring(ca.SpanStart, target.Span.End - ca.SpanStart));
        }
        return Short(target);
    }

    static ExpressionSyntax PatternTargetOf(SyntaxNode pat)
    {
        for (var cur = pat.Parent; cur != null; cur = cur.Parent)
        {
            if (cur is IsPatternExpressionSyntax ip) return ip.Expression;
            if (cur is CasePatternSwitchLabelSyntax)
                return cur.Ancestors().OfType<SwitchStatementSyntax>().FirstOrDefault()?.Expression;
            if (cur is SwitchExpressionArmSyntax)
                return cur.Ancestors().OfType<SwitchExpressionSyntax>().FirstOrDefault()?.GoverningExpression;
        }
        return null;
    }

    static IEnumerable<string> DesignationNames(SyntaxNode node)
    {
        foreach (var svd in node.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>())
        {
            var id = svd.Identifier.Text;
            if (!string.IsNullOrEmpty(id) && id != "_") yield return id;
        }
    }

    static IEnumerable<string> TupleTargetNames(ExpressionSyntax expr)
    {
        var u = Unwrap(expr);
        if (u is IdentifierNameSyntax id)
        {
            if (id.Identifier.Text != "_") yield return id.Identifier.Text;
        }
        else if (u is DeclarationExpressionSyntax de)
        {
            foreach (var name in DesignationNames(de.Designation)) yield return name;
        }
        else if (u is TupleExpressionSyntax tup)
        {
            foreach (var arg in tup.Arguments)
                foreach (var name in TupleTargetNames(arg.Expression)) yield return name;
        }
    }

    static void Writes(SyntaxNode body, string sourceText, string currentCls, HashSet<string> projectMethods, List<object> writes, Dictionary<string, string> locals, List<object> bindings)
    {
        void AddWrite(string kind, ExpressionSyntax target, SyntaxNode at, bool bare)
        {
            var rts = RootsOf(target, projectMethods, currentCls, forWriteTarget: true);
            writes.Add(new { kind, target = TargetText(target, sourceText), root = rts.Count > 0 ? rts[0] : "", roots = rts, bare, line = Line(at) });
        }
        void AddBind(string name, List<string> roots, bool isRef)
        {
            if (string.IsNullOrEmpty(name) || name == "_" || roots.Count == 0) return;
            bindings.Add(new { name, roots, isRef });
        }

        foreach (var n in body.DescendantNodes())
        {
            switch (n)
            {
                case AssignmentExpressionSyntax a when !(a.Left is DeclarationExpressionSyntax) && !(a.Parent is InitializerExpressionSyntax):
                    if (a.Left is TupleExpressionSyntax)
                    {
                        var rts = RootsOf(a.Right, projectMethods, currentCls);
                        foreach (var nm in TupleTargetNames(a.Left)) AddBind(nm, rts, false);
                        foreach (var arg in ((TupleExpressionSyntax)a.Left).Arguments)
                        {
                            if (arg.Expression is DeclarationExpressionSyntax) continue;
                            if (Unwrap(arg.Expression) is IdentifierNameSyntax tid && tid.Identifier.Text == "_") continue;
                            AddWrite("assign", arg.Expression, a, IsBare(arg.Expression));
                        }
                    }
                    else
                    {
                        AddWrite("assign", a.Left, a, IsBare(a.Left));
                        if (a.IsKind(SyntaxKind.SimpleAssignmentExpression) && IsBare(a.Left))
                        {
                            var id = (IdentifierNameSyntax)Unwrap(a.Left);
                            AddBind(id.Identifier.Text, RootsOf(a.Right, projectMethods, currentCls), a.Right is RefExpressionSyntax);
                        }
                    }
                    break;
                case AssignmentExpressionSyntax a when a.Left is DeclarationExpressionSyntax de && !(a.Parent is InitializerExpressionSyntax):
                {
                    var rts = RootsOf(a.Right, projectMethods, currentCls);
                    foreach (var nm in DesignationNames(de.Designation)) AddBind(nm, rts, false);
                    break;
                }
                case PostfixUnaryExpressionSyntax pu when pu.IsKind(SyntaxKind.PostIncrementExpression) || pu.IsKind(SyntaxKind.PostDecrementExpression):
                    AddWrite("incdec", pu.Operand, pu, IsBare(pu.Operand));
                    break;
                case PrefixUnaryExpressionSyntax pr when pr.IsKind(SyntaxKind.PreIncrementExpression) || pr.IsKind(SyntaxKind.PreDecrementExpression):
                    AddWrite("incdec", pr.Operand, pr, IsBare(pr.Operand));
                    break;
                case ArgumentSyntax arg when arg.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || arg.RefKindKeyword.IsKind(SyntaxKind.RefKeyword):
                    if (arg.Expression is DeclarationExpressionSyntax ode)
                    {
                        if (arg.RefKindKeyword.IsKind(SyntaxKind.OutKeyword))
                        {
                            var inv = arg.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault();
                            var rts = new List<string>();
                            if (inv != null)
                            {
                                if (inv.Expression is MemberAccessExpressionSyntax ma) rts = RootsOf(ma.Expression, projectMethods, currentCls);
                                else if (inv.Expression is MemberBindingExpressionSyntax mb)
                                {
                                    var ca = TopConditionalOf(mb);
                                    if (ca != null) rts = RootsOf(ca.Expression, projectMethods, currentCls);
                                }
                            }
                            foreach (var nm in DesignationNames(ode.Designation)) AddBind(nm, rts, false);
                        }
                    }
                    else if (!(Unwrap(arg.Expression) is IdentifierNameSyntax did && did.Identifier.Text == "_"))
                    {
                        var rk = arg.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) ? "arg:out" : "arg:ref";
                        AddWrite(rk, arg.Expression, arg, IsBare(arg.Expression));
                    }
                    break;
                case InvocationExpressionSyntax inv when inv.Expression is MemberAccessExpressionSyntax ma && ma.Name.Identifier.Text == "CopyTo" && inv.ArgumentList.Arguments.Count >= 1:
                    AddWrite("call:CopyTo", inv.ArgumentList.Arguments[0].Expression, inv, false);
                    break;
                case InvocationExpressionSyntax inv when inv.Expression is MemberBindingExpressionSyntax mb && mb.Name.Identifier.Text == "CopyTo" && inv.ArgumentList.Arguments.Count >= 1:
                    AddWrite("call:CopyTo", inv.ArgumentList.Arguments[0].Expression, inv, false);
                    break;
                case InvocationExpressionSyntax inv when inv.Expression is MemberAccessExpressionSyntax ma && IsChangingCall(ma.Name.Identifier.Text, inv):
                    AddWrite("call:" + ma.Name.Identifier.Text, ma.Expression, inv, false);
                    break;
                case InvocationExpressionSyntax inv when inv.Expression is MemberBindingExpressionSyntax mb && IsChangingCall(mb.Name.Identifier.Text, inv):
                {
                    var ca = TopConditionalOf(mb);
                    if (ca != null) AddWrite("call:" + mb.Name.Identifier.Text, ca.Expression, inv, false);
                    break;
                }
                case VariableDeclaratorSyntax v when v.Initializer != null:
                {
                    locals[v.Identifier.Text] = Short(v.Initializer.Value);
                    bool isRef = v.Initializer.Value is RefExpressionSyntax
                        || (v.Parent is VariableDeclarationSyntax vd && vd.Type is RefTypeSyntax);
                    AddBind(v.Identifier.Text, RootsOf(v.Initializer.Value, projectMethods, currentCls), isRef);
                    break;
                }
                case ForEachStatementSyntax fe:
                    AddBind(fe.Identifier.Text, RootsOf(fe.Expression, projectMethods, currentCls), false);
                    break;
                case ForEachVariableStatementSyntax fev:
                {
                    var rts = RootsOf(fev.Expression, projectMethods, currentCls);
                    foreach (var nm in TupleTargetNames(fev.Variable)) AddBind(nm, rts, false);
                    break;
                }
                case DeclarationPatternSyntax dp:
                {
                    var tgt = PatternTargetOf(dp);
                    if (tgt != null)
                    {
                        var rts = RootsOf(tgt, projectMethods, currentCls);
                        foreach (var nm in DesignationNames(dp.Designation)) AddBind(nm, rts, false);
                    }
                    break;
                }
                case VarPatternSyntax vp:
                {
                    var tgt = PatternTargetOf(vp);
                    if (tgt != null)
                    {
                        var rts = RootsOf(tgt, projectMethods, currentCls);
                        foreach (var nm in DesignationNames(vp.Designation)) AddBind(nm, rts, false);
                    }
                    break;
                }
                case RecursivePatternSyntax rp when rp.Designation != null:
                {
                    var tgt = PatternTargetOf(rp);
                    if (tgt != null)
                    {
                        var rts = RootsOf(tgt, projectMethods, currentCls);
                        foreach (var nm in DesignationNames(rp.Designation)) AddBind(nm, rts, false);
                    }
                    break;
                }
            }
        }
    }

    static void Walk(SyntaxNode body, string sourceText, string currentCls, HashSet<string> projectMethods, List<object> calls, List<object> unresolved)
    {
        void Un(string kind, SyntaxNode n, List<string> uroots, string uname, int args = -1, string customText = null)
        {
            var rts = uroots ?? new List<string>();
            unresolved.Add(new { kind, text = customText ?? Short(n), root = rts.Count > 0 ? rts[0] : "", roots = rts, name = uname ?? "", line = Line(n), args });
        }
        foreach (var n in body.DescendantNodes())
        {
            if (n is InvocationExpressionSyntax inv)
            {
                switch (inv.Expression)
                {
                    case IdentifierNameSyntax id:
                        calls.Add(new { q = (string)null, name = id.Identifier.Text, line = Line(inv), args = inv.ArgumentList.Arguments.Count });
                        break;
                    case GenericNameSyntax g:
                        Un("generic", g, null, g.Identifier.Text, inv.ArgumentList.Arguments.Count);
                        break;
                    case MemberAccessExpressionSyntax ma:
                        if (ma.Name is GenericNameSyntax)
                        {
                            var rts = RootsOf(ma.Expression, projectMethods, currentCls);
                            Un("generic", ma, rts, ma.Name.Identifier.Text, inv.ArgumentList.Arguments.Count);
                        }
                        else if (ma.Expression is ThisExpressionSyntax)
                            calls.Add(new { q = (string)null, name = ma.Name.Identifier.Text, line = Line(inv), args = inv.ArgumentList.Arguments.Count });
                        else if (ma.Expression is IdentifierNameSyntax rid && Upper(rid.Identifier.Text))
                            calls.Add(new { q = rid.Identifier.Text, name = ma.Name.Identifier.Text, line = Line(inv), args = inv.ArgumentList.Arguments.Count });
                        else
                        {
                            var rts = RootsOf(ma.Expression, projectMethods, currentCls);
                            string custom = null;
                            var binding = ma.Expression.DescendantNodesAndSelf().FirstOrDefault(x => x is MemberBindingExpressionSyntax || x is ElementBindingExpressionSyntax);
                            if (binding != null)
                            {
                                var ca = OutermostConditionalOf(binding);
                                if (ca != null && ma.Name.Span.End >= ca.SpanStart)
                                    custom = ShortStr(sourceText.Substring(ca.SpanStart, ma.Name.Span.End - ca.SpanStart));
                            }
                            Un("member", ma, rts, ma.Name.Identifier.Text, inv.ArgumentList.Arguments.Count, custom);
                        }
                        break;
                    case MemberBindingExpressionSyntax mb:
                    {
                        var ca = TopConditionalOf(mb);
                        var outerCa = OutermostConditionalOf(mb);
                        string normText = outerCa != null && mb.Name.Span.End >= outerCa.SpanStart
                            ? ShortStr(sourceText.Substring(outerCa.SpanStart, mb.Name.Span.End - outerCa.SpanStart))
                            : Short(mb.Parent?.Parent ?? mb);
                        var rts = ca != null ? RootsOf(ca.Expression, projectMethods, currentCls) : new List<string>();
                        Un("conditional", ca ?? (SyntaxNode)mb, rts, mb.Name.Identifier.Text, inv.ArgumentList.Arguments.Count, normText);
                        break;
                    }
                    default:
                        Un("other", inv.Expression, RootsOf(inv.Expression, projectMethods, currentCls), "", inv.ArgumentList.Arguments.Count);
                        break;
                }
            }
            else if (n is MemberAccessExpressionSyntax pa && !(pa.Parent is InvocationExpressionSyntax) && !(pa.Parent is MemberAccessExpressionSyntax)
                && pa.Expression is IdentifierNameSyntax pid && Upper(pid.Identifier.Text) && Upper(pa.Name.Identifier.Text))
                Un("property", pa, new List<string> { pid.Identifier.Text }, pa.Name.Identifier.Text);
            else if (n is ArgumentSyntax arg && arg.Expression is IdentifierNameSyntax aid && Upper(aid.Identifier.Text))
                Un("group", arg, new List<string> { aid.Identifier.Text }, aid.Identifier.Text);
        }
    }
}
