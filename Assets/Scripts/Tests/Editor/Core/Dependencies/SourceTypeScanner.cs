using System.Collections.Generic;
using System.Text;

namespace EmpireAtWar.Tests.Editor
{
    // Lists every top-level type a C# file declares, as CLR full names ("Ns.Name`2"). A light lexer, not a parser:
    // comments, strings, chars and preprocessor lines are blanked, then braces are tracked so that only declarations
    // enclosed by namespaces alone count. Nested types are skipped on purpose: the dependency test folds them into
    // their outermost type. Every file is scanned, so a file holding several types maps each of them.
    internal static class SourceTypeScanner
    {
        private static readonly HashSet<string> TYPE_KEYWORDS = new HashSet<string>
        {
            "class", "struct", "interface", "enum", "record"
        };

        public static List<string> ScanTopLevelTypes(string source)
        {
            List<string> tokens = Tokenize(Sanitize(source));
            List<string> result = new List<string>();
            Stack<string> namespaceScopes = new Stack<string>(); // null entry = a non-namespace scope
            string fileNamespace = string.Empty;

            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                if (token == "{")
                {
                    namespaceScopes.Push(null);
                    continue;
                }
                if (token == "}")
                {
                    namespaceScopes.Pop();
                    continue;
                }
                if (!IsNamespaceLevel(namespaceScopes))
                    continue;

                if (token == "namespace")
                {
                    StringBuilder name = new StringBuilder();
                    i++;
                    while (i < tokens.Count && tokens[i] != "{" && tokens[i] != ";")
                        name.Append(tokens[i++]);
                    if (tokens[i] == ";")
                        fileNamespace = name.ToString();
                    else
                        namespaceScopes.Push(Combine(CurrentNamespace(fileNamespace, namespaceScopes), name.ToString()));
                    continue;
                }

                if (token == "delegate")
                {
                    i = ReadDelegate(tokens, i, CurrentNamespace(fileNamespace, namespaceScopes), result);
                    continue;
                }

                if (!TYPE_KEYWORDS.Contains(token))
                    continue;

                int nameIndex = i + 1;
                if (token == "record" && (tokens[nameIndex] == "struct" || tokens[nameIndex] == "class"))
                    nameIndex++;
                string typeName = tokens[nameIndex];
                int arity = 0;
                int next = nameIndex + 1;
                if (next < tokens.Count && tokens[next] == "<")
                    next = ReadArity(tokens, next, out arity);
                result.Add(ClrName(CurrentNamespace(fileNamespace, namespaceScopes), typeName, arity));

                int parenDepth = 0;
                for (i = next; i < tokens.Count; i++)
                {
                    if (tokens[i] == "(")
                        parenDepth++;
                    else if (tokens[i] == ")")
                        parenDepth--;
                    else if (parenDepth == 0 && tokens[i] == "{")
                    {
                        namespaceScopes.Push(null);
                        break;
                    }
                    else if (parenDepth == 0 && tokens[i] == ";")
                        break;
                }
            }
            return result;
        }

        private static bool IsNamespaceLevel(Stack<string> scopes)
        {
            foreach (string scope in scopes)
                if (scope == null)
                    return false;
            return true;
        }

        private static string CurrentNamespace(string fileNamespace, Stack<string> scopes)
        {
            return scopes.Count > 0 ? scopes.Peek() : fileNamespace;
        }

        private static string Combine(string outer, string inner)
        {
            return outer.Length == 0 ? inner : outer + "." + inner;
        }

        private static string ClrName(string ns, string name, int arity)
        {
            string simple = arity > 0 ? name + "`" + arity : name;
            return Combine(ns, simple);
        }

        // tokens[start] == "<"; returns the index after the matching ">".
        private static int ReadArity(List<string> tokens, int start, out int arity)
        {
            int depth = 0;
            int commas = 0;
            int i = start;
            for (; i < tokens.Count; i++)
            {
                if (tokens[i] == "<")
                    depth++;
                else if (tokens[i] == ">")
                {
                    depth--;
                    if (depth == 0)
                        break;
                }
                else if (tokens[i] == "," && depth == 1)
                    commas++;
            }
            arity = commas + 1;
            return i + 1;
        }

        // `delegate R Name<T>(params);` — the name sits before the last top-level parameter list.
        private static int ReadDelegate(List<string> tokens, int start, string ns, List<string> result)
        {
            int end = start;
            int parenDepth = 0;
            int lastOpenParen = -1;
            for (; end < tokens.Count; end++)
            {
                if (tokens[end] == "(")
                {
                    if (parenDepth == 0)
                        lastOpenParen = end;
                    parenDepth++;
                }
                else if (tokens[end] == ")")
                    parenDepth--;
                else if (parenDepth == 0 && tokens[end] == ";")
                    break;
            }

            int nameIndex = lastOpenParen - 1;
            int arity = 0;
            if (tokens[nameIndex] == ">")
            {
                int depth = 0;
                int commas = 0;
                for (; nameIndex > start; nameIndex--)
                {
                    if (tokens[nameIndex] == ">")
                        depth++;
                    else if (tokens[nameIndex] == "<")
                    {
                        depth--;
                        if (depth == 0)
                            break;
                    }
                    else if (tokens[nameIndex] == "," && depth == 1)
                        commas++;
                }
                arity = commas + 1;
                nameIndex--;
            }
            result.Add(ClrName(ns, tokens[nameIndex], arity));
            return end;
        }

        private static List<string> Tokenize(string text)
        {
            List<string> tokens = new List<string>();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                if (c == '@' || c == '_' || char.IsLetter(c))
                {
                    int start = c == '@' ? i + 1 : i;
                    i++;
                    while (i < text.Length && (text[i] == '_' || char.IsLetterOrDigit(text[i])))
                        i++;
                    tokens.Add(text.Substring(start, i - start));
                    continue;
                }
                if (char.IsDigit(c))
                {
                    while (i < text.Length && (text[i] == '_' || text[i] == '.' || char.IsLetterOrDigit(text[i])))
                        i++;
                    tokens.Add("0");
                    continue;
                }
                tokens.Add(c.ToString());
                i++;
            }
            return tokens;
        }

        // Replaces comments, string and char literals and preprocessor lines with a space.
        private static string Sanitize(string s)
        {
            StringBuilder output = new StringBuilder(s.Length);
            bool lineStart = true;
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                char next = i + 1 < s.Length ? s[i + 1] : '\0';
                if (c == '/' && next == '/')
                {
                    while (i < s.Length && s[i] != '\n')
                        i++;
                    output.Append(' ');
                    continue;
                }
                if (c == '/' && next == '*')
                {
                    int close = s.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                    i = close < 0 ? s.Length : close + 2;
                    output.Append(' ');
                    continue;
                }
                if (c == '#' && lineStart)
                {
                    while (i < s.Length && s[i] != '\n')
                        i++;
                    output.Append(' ');
                    continue;
                }
                if (IsStringStart(s, i))
                {
                    i = SkipString(s, i);
                    output.Append(' ');
                    lineStart = false;
                    continue;
                }
                if (c == '\'')
                {
                    i = SkipChar(s, i);
                    output.Append(' ');
                    lineStart = false;
                    continue;
                }

                if (c == '\n')
                    lineStart = true;
                else if (!char.IsWhiteSpace(c))
                    lineStart = false;
                output.Append(c);
                i++;
            }
            return output.ToString();
        }

        private static bool IsStringStart(string s, int i)
        {
            int j = i;
            while (j < s.Length && j < i + 2 && (s[j] == '@' || s[j] == '$'))
                j++;
            return j < s.Length && s[j] == '"';
        }

        // s[start] begins a string literal, optionally prefixed with @ and/or $. Returns the index after it.
        private static int SkipString(string s, int start)
        {
            bool verbatim = false;
            bool interpolated = false;
            int i = start;
            while (s[i] != '"')
            {
                verbatim |= s[i] == '@';
                interpolated |= s[i] == '$';
                i++;
            }
            i++;
            while (i < s.Length)
            {
                char c = s[i];
                char next = i + 1 < s.Length ? s[i + 1] : '\0';
                if (verbatim && c == '"')
                {
                    if (next == '"')
                    {
                        i += 2;
                        continue;
                    }
                    return i + 1;
                }
                if (!verbatim && c == '\\')
                {
                    i += 2;
                    continue;
                }
                if (!verbatim && (c == '"' || c == '\n'))
                    return i + 1;
                if (interpolated && c == '{')
                {
                    if (next == '{')
                    {
                        i += 2;
                        continue;
                    }
                    i = SkipInterpolationHole(s, i + 1);
                    continue;
                }
                if (interpolated && c == '}' && next == '}')
                {
                    i += 2;
                    continue;
                }
                i++;
            }
            return i;
        }

        private static int SkipInterpolationHole(string s, int start)
        {
            int depth = 1;
            int i = start;
            while (i < s.Length)
            {
                char c = s[i];
                if (IsStringStart(s, i))
                {
                    i = SkipString(s, i);
                    continue;
                }
                if (c == '\'')
                {
                    i = SkipChar(s, i);
                    continue;
                }
                if (c == '{')
                    depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                        return i + 1;
                }
                i++;
            }
            return i;
        }

        private static int SkipChar(string s, int start)
        {
            int i = start + 1;
            if (i < s.Length && s[i] == '\\')
                i += 2;
            while (i < s.Length && s[i] != '\'' && s[i] != '\n')
                i++;
            return i + 1;
        }
    }
}
