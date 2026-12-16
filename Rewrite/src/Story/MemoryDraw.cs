namespace HBRGOSakiMod.Story;

public enum StoryPoint { Ordinary, Ceremony, Memory }

public static class MemoryDraw
{
    // The saved coordinate list includes both types of forced event. The second
    // row in act one is always a gateway and is never eligible for a memory roll.
    public static StoryPoint Classify(int act, int row, bool marked)
    {
        if (!marked || act is < 0 or > 2) return StoryPoint.Ordinary;
        if (act == 0 && row == 2) return StoryPoint.Ceremony;
        return row >= 3 ? StoryPoint.Memory : StoryPoint.Ordinary;
    }

    // Keep the next ordinary event and the number of full laps when the host
    // populates its shared queue with stories that have their own selection rules.
    public static int FilterQueue<T>(List<T> events, int visited, Predicate<T> dedicated)
    {
        if (events.Count == 0) return visited;
        int laps = Math.DivRem(visited, events.Count, out int cursor);
        int next = 0;
        for (int i = 0; i < cursor; i++)
            if (!dedicated(events[i])) next++;
        events.RemoveAll(dedicated);
        return laps * events.Count + next;
    }

    public static string? Choose(string[] pool, IEnumerable<string> history,
        Func<string, bool> allowed, bool guaranteed, Func<float> next)
    {
        var options = pool.Where(allowed).ToArray();
        if (options.Length == 0 || !guaranteed && next() >= .3f) return null;
        var weights = pool.ToDictionary(k => k, _ => 1d);
        if (pool.Length > 1)
            foreach (string seen in history.Where(weights.ContainsKey))
            {
                double lost = weights[seen] * .5;
                foreach (string key in pool) weights[key] += key == seen ? -lost : lost / (pool.Length - 1);
            }
        double pick = next() * options.Sum(id => weights[id]);
        foreach (string key in options)
            if ((pick -= weights[key]) < 0) return key;
        return options[^1];
    }
}
