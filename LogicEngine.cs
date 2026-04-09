using System.Text;

/// <summary>
/// Parses and evaluates the lightweight logic DSL used by the application.
/// </summary>
public sealed class LogicEngine
{
    private readonly Dictionary<string, EntityKnowledge> knowledgeBase = new(StringComparer.Ordinal);

    /// <summary>
    /// Incorporates one or more entity definitions into the knowledge base.
    /// </summary>
    /// <param name="source">The DSL source to parse.</param>
    public void Incorporate(string source)
    {
        foreach (FactBlock block in LogicParser.ParseKnowledge(source))
        {
            string key = LogicText.CreateKey(block.Head);

            if (!knowledgeBase.TryGetValue(key, out EntityKnowledge? entity))
            {
                entity = new EntityKnowledge(block.Head);
                knowledgeBase.Add(key, entity);
            }

            entity.AddAssertions(block.Assertions);
        }
    }

    /// <summary>
    /// Evaluates a natural-language-style query such as "Thing(car) is electric?".
    /// </summary>
    /// <param name="query">The query to evaluate.</param>
    /// <returns><see langword="true"/> when the query can be satisfied; otherwise <see langword="false"/>.</returns>
    public bool Query(string query)
    {
        QueryStatement parsedQuery = LogicParser.ParseQuery(query);
        string key = LogicText.CreateKey(parsedQuery.Subject);

        if (!knowledgeBase.TryGetValue(key, out EntityKnowledge? entity))
        {
            return false;
        }

        return new LogicMatcher(entity).Matches(parsedQuery);
    }
}

internal sealed class EntityKnowledge(PredicateTerm head)
{
    private readonly List<Assertion> assertions = [];

    public PredicateTerm Head { get; } = head;

    public IReadOnlyList<Assertion> Assertions => assertions;

    public void AddAssertions(IEnumerable<Assertion> newAssertions)
    {
        assertions.AddRange(newAssertions);
    }
}

internal sealed class LogicMatcher(EntityKnowledge entity)
{
    public bool Matches(QueryStatement query)
    {
        string[] targetPredicates = RelationMap.Resolve(query.Relation);
        List<string> candidates = [];

        for (int index = 0; index < entity.Assertions.Count; index++)
        {
            Assertion assertion = entity.Assertions[index];

            if (!targetPredicates.Contains(LogicText.Normalize(assertion.Term.Name), StringComparer.Ordinal))
            {
                continue;
            }

            if (!IsAssertionSatisfied(index, []))
            {
                continue;
            }

            candidates.Add(assertion.Term.Value);
        }

        return LogicText.ContainsEquivalent(candidates, query.Target);
    }

    private bool IsAssertionSatisfied(int index, HashSet<int> evaluationStack)
    {
        if (!evaluationStack.Add(index))
        {
            return false;
        }

        try
        {
            Assertion assertion = entity.Assertions[index];
            return assertion.Condition is null || EvaluateCondition(assertion.Condition, evaluationStack);
        }
        finally
        {
            evaluationStack.Remove(index);
        }
    }

    private bool EvaluateCondition(Condition condition, HashSet<int> evaluationStack)
    {
        return condition switch
        {
            PredicateCondition predicate => HasSatisfiedTerm(predicate.Term, evaluationStack),
            NotCondition negated => !EvaluateCondition(negated.Inner, evaluationStack),
            ComparisonCondition comparison =>
                HasSatisfiedTerm(comparison.Left, evaluationStack) && EvaluateCondition(comparison.Right, evaluationStack),
            _ => false
        };
    }

    private bool HasSatisfiedTerm(PredicateTerm term, HashSet<int> evaluationStack)
    {
        for (int index = 0; index < entity.Assertions.Count; index++)
        {
            Assertion assertion = entity.Assertions[index];

            if (!LogicText.TermsMatch(assertion.Term, term))
            {
                continue;
            }

            if (IsAssertionSatisfied(index, evaluationStack))
            {
                return true;
            }
        }

        return false;
    }
}

internal static class RelationMap
{
    public static string[] Resolve(string relation)
    {
        return LogicText.Normalize(relation) switch
        {
            "is" => ["is", "kind"],
            "has" => ["has", "property"],
            _ => [LogicText.Normalize(relation)]
        };
    }
}

internal static class LogicParser
{
    public static IReadOnlyList<FactBlock> ParseKnowledge(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return [];
        }

        string[] lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        List<FactBlock> blocks = [];

        for (int index = 0; index < lines.Length;)
        {
            string currentLine = lines[index].Trim();

            if (ShouldIgnore(currentLine))
            {
                index++;
                continue;
            }

            if (!currentLine.EndsWith("->", StringComparison.Ordinal))
            {
                throw new FormatException($"Expected an entity declaration at line {index + 1}.");
            }

            PredicateTerm head = ParseTerm(currentLine[..^2].Trim(), index + 1);
            List<Assertion> assertions = [];
            index++;

            while (index < lines.Length)
            {
                string rawLine = lines[index];
                string trimmedLine = rawLine.Trim();

                if (ShouldIgnore(trimmedLine))
                {
                    index++;
                    continue;
                }

                if (trimmedLine.EndsWith("->", StringComparison.Ordinal))
                {
                    break;
                }

                if (!trimmedLine.StartsWith("|", StringComparison.Ordinal))
                {
                    throw new FormatException($"Expected a rule clause at line {index + 1}.");
                }

                assertions.Add(ParseAssertion(trimmedLine[1..].Trim(), index + 1));
                index++;
            }

            blocks.Add(new FactBlock(head, assertions));
        }

        return blocks;
    }

    public static QueryStatement ParseQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new FormatException("Query cannot be empty.");
        }

        string trimmedQuery = query.Trim();

        if (trimmedQuery.EndsWith('?'))
        {
            trimmedQuery = trimmedQuery[..^1].TrimEnd();
        }

        int firstSeparator = FindTopLevelSeparator(trimmedQuery, " ");
        if (firstSeparator < 0)
        {
            throw new FormatException("Query must start with an entity reference.");
        }

        string subjectText = trimmedQuery[..firstSeparator].Trim();
        string remainder = trimmedQuery[(firstSeparator + 1)..].Trim();
        int secondSeparator = remainder.IndexOf(' ');

        if (secondSeparator < 0)
        {
            throw new FormatException("Query must contain a relation and a target value.");
        }

        string relation = remainder[..secondSeparator].Trim();
        string target = remainder[(secondSeparator + 1)..].Trim();

        if (target.Length == 0)
        {
            throw new FormatException("Query target cannot be empty.");
        }

        return new QueryStatement(ParseTerm(subjectText, 1), relation, target);
    }

    private static Assertion ParseAssertion(string clauseText, int lineNumber)
    {
        (string Left, string Right)? conditionalSplit = SplitTopLevel(clauseText, " if ");

        if (conditionalSplit is null)
        {
            return new Assertion(ParseTerm(clauseText, lineNumber), null);
        }

        PredicateTerm term = ParseTerm(conditionalSplit.Value.Left.Trim(), lineNumber);
        string conditionText = StripWrappingParentheses(conditionalSplit.Value.Right.Trim());
        Condition condition = ParseCondition(conditionText, lineNumber);

        return new Assertion(term, condition);
    }

    private static Condition ParseCondition(string conditionText, int lineNumber)
    {
        string trimmed = StripWrappingParentheses(conditionText.Trim());

        if (IsWrappedBy(trimmed, "Not("))
        {
            string inner = trimmed[4..^1];
            return new NotCondition(ParseCondition(inner, lineNumber));
        }

        (string Left, string Right)? comparison = SplitTopLevel(trimmed, " is ");
        if (comparison is not null)
        {
            PredicateTerm left = ParseTerm(comparison.Value.Left.Trim(), lineNumber);
            Condition right = ParseCondition(comparison.Value.Right.Trim(), lineNumber);
            return new ComparisonCondition(left, right);
        }

        return new PredicateCondition(ParseTerm(trimmed, lineNumber));
    }

    private static PredicateTerm ParseTerm(string termText, int lineNumber)
    {
        int openParenthesis = termText.IndexOf('(');
        int closeParenthesis = termText.LastIndexOf(')');

        if (openParenthesis <= 0 || closeParenthesis != termText.Length - 1)
        {
            throw new FormatException($"Invalid term '{termText}' at line {lineNumber}.");
        }

        string name = termText[..openParenthesis].Trim();
        string value = termText[(openParenthesis + 1)..closeParenthesis].Trim();

        if (name.Length == 0 || value.Length == 0)
        {
            throw new FormatException($"Invalid term '{termText}' at line {lineNumber}.");
        }

        return new PredicateTerm(name, value);
    }

    private static bool ShouldIgnore(string line)
    {
        return line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal);
    }

    private static bool IsWrappedBy(string text, string prefix)
    {
        return text.StartsWith(prefix, StringComparison.Ordinal) && text.EndsWith(')') &&
            EnclosesWholeExpression(text[prefix.Length..^1]);
    }

    private static string StripWrappingParentheses(string text)
    {
        string candidate = text;

        while (candidate.Length >= 2 && candidate[0] == '(' && candidate[^1] == ')' && EnclosesWholeExpression(candidate[1..^1]))
        {
            candidate = candidate[1..^1].Trim();
        }

        return candidate;
    }

    private static bool EnclosesWholeExpression(string text)
    {
        int depth = 0;

        foreach (char character in text)
        {
            if (character == '(')
            {
                depth++;
            }
            else if (character == ')')
            {
                depth--;

                if (depth < 0)
                {
                    return false;
                }
            }
        }

        return depth == 0;
    }

    private static (string Left, string Right)? SplitTopLevel(string text, string separator)
    {
        int depth = 0;

        for (int index = 0; index <= text.Length - separator.Length; index++)
        {
            char character = text[index];

            if (character == '(')
            {
                depth++;
            }
            else if (character == ')')
            {
                depth--;
            }

            if (depth == 0 && text.AsSpan(index).StartsWith(separator, StringComparison.Ordinal))
            {
                return (text[..index], text[(index + separator.Length)..]);
            }
        }

        return null;
    }

    private static int FindTopLevelSeparator(string text, string separator)
    {
        int depth = 0;

        for (int index = 0; index <= text.Length - separator.Length; index++)
        {
            char character = text[index];

            if (character == '(')
            {
                depth++;
            }
            else if (character == ')')
            {
                depth--;
            }

            if (depth == 0 && text.AsSpan(index).StartsWith(separator, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }
}

internal static class LogicText
{
    public static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        StringBuilder builder = new(value.Length);

        foreach (char character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }

    public static bool TermsMatch(PredicateTerm left, PredicateTerm right)
    {
        return Normalize(left.Name) == Normalize(right.Name) && Normalize(left.Value) == Normalize(right.Value);
    }

    public static string CreateKey(PredicateTerm term)
    {
        return $"{Normalize(term.Name)}:{Normalize(term.Value)}";
    }

    public static bool ContainsEquivalent(IEnumerable<string> candidates, string target)
    {
        string normalizedTarget = Normalize(target);
        string? bestCandidate = null;
        int bestDistance = int.MaxValue;
        bool ambiguous = false;

        foreach (string candidate in candidates)
        {
            string normalizedCandidate = Normalize(candidate);

            if (normalizedCandidate == normalizedTarget)
            {
                return true;
            }

            int distance = LevenshteinDistance(normalizedTarget, normalizedCandidate);
            int maxDistance = normalizedTarget.Length <= 4 ? 1 : 2;

            if (distance > maxDistance)
            {
                continue;
            }

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestCandidate = normalizedCandidate;
                ambiguous = false;
                continue;
            }

            if (distance == bestDistance && bestCandidate is not null && bestCandidate != normalizedCandidate)
            {
                ambiguous = true;
            }
        }

        return bestDistance != int.MaxValue && !ambiguous;
    }

    private static int LevenshteinDistance(string left, string right)
    {
        if (left.Length == 0)
        {
            return right.Length;
        }

        if (right.Length == 0)
        {
            return left.Length;
        }

        int[] previous = new int[right.Length + 1];
        int[] current = new int[right.Length + 1];

        for (int index = 0; index <= right.Length; index++)
        {
            previous[index] = index;
        }

        for (int leftIndex = 1; leftIndex <= left.Length; leftIndex++)
        {
            current[0] = leftIndex;

            for (int rightIndex = 1; rightIndex <= right.Length; rightIndex++)
            {
                int cost = left[leftIndex - 1] == right[rightIndex - 1] ? 0 : 1;
                current[rightIndex] = Math.Min(
                    Math.Min(current[rightIndex - 1] + 1, previous[rightIndex] + 1),
                    previous[rightIndex - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }
}

internal abstract record Condition;

internal sealed record PredicateCondition(PredicateTerm Term) : Condition;

internal sealed record NotCondition(Condition Inner) : Condition;

internal sealed record ComparisonCondition(PredicateTerm Left, Condition Right) : Condition;

internal sealed record FactBlock(PredicateTerm Head, IReadOnlyList<Assertion> Assertions);

internal sealed record Assertion(PredicateTerm Term, Condition? Condition);

internal sealed record PredicateTerm(string Name, string Value);

internal sealed record QueryStatement(PredicateTerm Subject, string Relation, string Target);
