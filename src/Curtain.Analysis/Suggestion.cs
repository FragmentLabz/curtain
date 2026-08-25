namespace Curtain.Analysis;

// "did you mean 'speed'?" — picks the candidate name with the smallest edit
// distance from what the user typed.
public static class Suggestion
{
    // Returns the closest name, or null if nothing is close enough.
    public static string? Closest(string typed, IEnumerable<string> candidates)
    {
        string? best = null;
        int bestDistance = int.MaxValue;

        foreach (string candidate in candidates)
        {
            int distance = EditDistance(typed.ToLowerInvariant(), candidate.ToLowerInvariant());

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        if (best == null)
        {
            return null;
        }

        // Roughly one mistake per three characters, capped at three.
        int allowed = typed.Length / 3;
        if (allowed < 1) allowed = 1;
        if (allowed > 3) allowed = 3;

        if (bestDistance > allowed)
        {
            return null;
        }

        return best;
    }

    // Levenshtein distance. grid[i, j] is the distance between the first i
    // characters of `a` and the first j characters of `b`.
    public static int EditDistance(string a, string b)
    {
        int[,] grid = new int[a.Length + 1, b.Length + 1];

        // First row and column: i deletes, or j inserts.
        for (int i = 0; i <= a.Length; i++)
        {
            grid[i, 0] = i;
        }

        for (int j = 0; j <= b.Length; j++)
        {
            grid[0, j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int costOfSwap;
                if (a[i - 1] == b[j - 1])
                {
                    costOfSwap = 0;
                }
                else
                {
                    costOfSwap = 1;
                }

                int delete = grid[i - 1, j] + 1;
                int insert = grid[i, j - 1] + 1;
                int swap = grid[i - 1, j - 1] + costOfSwap;

                int smallest = delete;
                if (insert < smallest) smallest = insert;
                if (swap < smallest) smallest = swap;

                grid[i, j] = smallest;
            }
        }

        return grid[a.Length, b.Length];
    }
}
