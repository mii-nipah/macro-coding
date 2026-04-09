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
        return new LogicMatcher(knowledgeBase).Matches(parsedQuery);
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

internal sealed class LogicMatcher(IReadOnlyDictionary<string, EntityKnowledge> knowledgeBase)
{
    public bool Matches(QueryStatement query)
    {
        string key = LogicText.CreateKey(query.Subject);

        if (!knowledgeBase.TryGetValue(key, out EntityKnowledge? entity))
        {
            return false;
        }

        return MatchesEntity(entity, query.Relation, query.Target, []);
    }

    private bool MatchesEntity(EntityKnowledge entity, string relation, string target, HashSet<string> visitedEntities)
    {
        string entityKey = LogicText.CreateKey(entity.Head);

        if (!visitedEntities.Add(entityKey))
        {
            return false;
        }

        try
        {
            string[] targetPredicates = RelationMap.Resolve(relation);

            for (int index = 0; index < entity.Assertions.Count; index++)
            {
                Assertion assertion = entity.Assertions[index];

                if (!targetPredicates.Contains(LogicText.Normalize(assertion.Term.Name), StringComparer.Ordinal))
                {
                    continue;
                }

                if (!IsAssertionSatisfied(entity, index, []))
                {
                    continue;
                }

                if (LogicText.AreEquivalent(assertion.Term.Value, target))
                {
                    return true;
                }

                foreach (EntityKnowledge relatedEntity in GetRelatedEntities(entity, assertion))
                {
                    if (MatchesEntity(relatedEntity, relation, target, visitedEntities))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        finally
        {
            visitedEntities.Remove(entityKey);
        }
    }

    private IEnumerable<EntityKnowledge> GetRelatedEntities(EntityKnowledge entity, Assertion assertion)
    {
        List<EntityKnowledge> relatedEntities = [];
        HashSet<string> yieldedKeys = [];
        string currentEntityKey = LogicText.CreateKey(entity.Head);

        if (RelationMap.IsClassification(assertion.Term.Name))
        {
            PredicateTerm sameHeadReference = new(entity.Head.Name, assertion.Term.Value);
            string sameHeadKey = LogicText.CreateKey(sameHeadReference);

            if (sameHeadKey != currentEntityKey && yieldedKeys.Add(sameHeadKey) &&
                knowledgeBase.TryGetValue(sameHeadKey, out EntityKnowledge? sameHeadEntity))
            {
                relatedEntities.Add(sameHeadEntity);
            }
        }

        string termKey = LogicText.CreateKey(assertion.Term);

        if (termKey != currentEntityKey && yieldedKeys.Add(termKey) &&
            knowledgeBase.TryGetValue(termKey, out EntityKnowledge? termEntity))
        {
            relatedEntities.Add(termEntity);
        }

        return relatedEntities;
    }

    private bool IsAssertionSatisfied(EntityKnowledge entity, int index, HashSet<int> evaluationStack)
    {
        if (!evaluationStack.Add(index))
        {
            return false;
        }

        try
        {
            Assertion assertion = entity.Assertions[index];
            return assertion.Condition is null || EvaluateCondition(entity, assertion.Condition, evaluationStack);
        }
        finally
        {
            evaluationStack.Remove(index);
        }
    }

    private bool EvaluateCondition(EntityKnowledge entity, Condition condition, HashSet<int> evaluationStack)
    {
        return condition switch
        {
            PredicateCondition predicate => HasSatisfiedTerm(entity, predicate.Term, evaluationStack),
            NotCondition negated => !EvaluateCondition(entity, negated.Inner, evaluationStack),
            ComparisonCondition comparison =>
                HasSatisfiedTerm(entity, comparison.Left, evaluationStack) && EvaluateCondition(entity, comparison.Right, evaluationStack),
            _ => false
        };
    }

    private bool HasSatisfiedTerm(EntityKnowledge entity, PredicateTerm term, HashSet<int> evaluationStack)
    {
        for (int index = 0; index < entity.Assertions.Count; index++)
        {
            Assertion assertion = entity.Assertions[index];

            if (!LogicText.TermsMatch(assertion.Term, term))
            {
                continue;
            }

            if (IsAssertionSatisfied(entity, index, evaluationStack))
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

    public static bool IsClassification(string relation)
    {
        return LogicText.Normalize(relation) is "is" or "kind";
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
    public static bool AreEquivalent(string left, string right)
    {
        return ContainsEquivalent([left], right);
    }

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

            int distance = TypoDistance(normalizedTarget, normalizedCandidate);
            int maxDistance = Math.Min(normalizedTarget.Length, normalizedCandidate.Length) >= 5 ? 1 : 0;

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

    private static int TypoDistance(string left, string right)
    {
        if (left.Length == 0)
        {
            return right.Length;
        }

        if (right.Length == 0)
        {
            return left.Length;
        }

        int[,] distances = new int[left.Length + 1, right.Length + 1];

        for (int leftIndex = 0; leftIndex <= left.Length; leftIndex++)
        {
            distances[leftIndex, 0] = leftIndex;
        }

        for (int rightIndex = 0; rightIndex <= right.Length; rightIndex++)
        {
            distances[0, rightIndex] = rightIndex;
        }

        for (int leftIndex = 1; leftIndex <= left.Length; leftIndex++)
        {
            for (int rightIndex = 1; rightIndex <= right.Length; rightIndex++)
            {
                int cost = left[leftIndex - 1] == right[rightIndex - 1] ? 0 : 1;
                int distance = Math.Min(
                    Math.Min(distances[leftIndex - 1, rightIndex] + 1, distances[leftIndex, rightIndex - 1] + 1),
                    distances[leftIndex - 1, rightIndex - 1] + cost);

                if (leftIndex > 1 && rightIndex > 1 &&
                    left[leftIndex - 1] == right[rightIndex - 2] &&
                    left[leftIndex - 2] == right[rightIndex - 1])
                {
                    distance = Math.Min(distance, distances[leftIndex - 2, rightIndex - 2] + 1);
                }

                distances[leftIndex, rightIndex] = distance;
            }
        }

        return distances[left.Length, right.Length];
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
