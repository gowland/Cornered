namespace Cornered.Engine.Ai;

public sealed record EvolutionOptions
{
    public int Generations { get; init; } = 20;

    public int PopulationSize { get; init; } = 16;

    /// <summary>Games per candidate per generation; must be a multiple of 4 so each candidate plays every colour.</summary>
    public int GamesPerCandidate { get; init; } = 16;

    public int Elites { get; init; } = 2;

    public double MutationRate { get; init; } = 0.3;

    public int MaxTurns { get; init; } = 1000;

    public int Seed { get; init; } = 1;
}

public sealed record GenerationReport(int Generation, double BestFitness, double MeanFitness, HeuristicWeights Best);

public sealed record EvolutionResult(HeuristicWeights Best, double Fitness, IReadOnlyList<GenerationReport> History);

/// <summary>
/// Genetic algorithm over <see cref="HeuristicWeights"/>. Each candidate plays games against the default heuristic,
/// a random agent, and a rival drawn from the current population; fitness is its mean share of victories.
/// </summary>
public static class Evolution
{
    // Search bounds per weight, in HeuristicWeights.ToArray() order.
    private static readonly double[] Min = [-10, -10, -10, -10, -10, -10, -60];
    private static readonly double[] Max = [10, 10, 10, 10, 10, 10, 0];

    public static EvolutionResult Run(EvolutionOptions options, IProgress<GenerationReport>? progress = null)
    {
        if (options.PopulationSize < 4 || options.Generations < 1 || options.Elites >= options.PopulationSize)
        {
            throw new ArgumentException("Need at least 4 candidates, 1 generation, and fewer elites than candidates.");
        }

        if (options.GamesPerCandidate < 4 || options.GamesPerCandidate % 4 != 0)
        {
            throw new ArgumentException("GamesPerCandidate must be a positive multiple of 4.");
        }

        var random = new Random(options.Seed);
        var population = new List<double[]> { HeuristicWeights.Default.ToArray() };
        while (population.Count < options.PopulationSize)
        {
            population.Add(Enumerable.Range(0, HeuristicWeights.Count)
                .Select(i => Min[i] + (random.NextDouble() * (Max[i] - Min[i])))
                .ToArray());
        }

        var history = new List<GenerationReport>();
        List<(double Fitness, double[] Genes)> ranked = [];
        for (var generation = 0; generation < options.Generations; generation++)
        {
            // Every candidate in a generation uses the same game seeds (common random numbers) to cut noise.
            var gameSeed = options.Seed + ((generation + 1) * 1_000_003);
            var rivals = population.Select(HeuristicWeights.FromArray).ToArray();
            var fitness = new double[population.Count];
            Parallel.For(0, population.Count, i =>
                fitness[i] = Fitness(
                    HeuristicWeights.FromArray(population[i]),
                    rivals.Where((_, r) => r != i).ToArray(),
                    options.GamesPerCandidate,
                    gameSeed,
                    options.MaxTurns,
                    new Random(gameSeed ^ (i * 7919))));

            ranked = population.Select((genes, i) => (fitness[i], genes)).OrderByDescending(c => c.Item1).ToList();
            var report = new GenerationReport(
                generation + 1,
                ranked[0].Fitness,
                fitness.Average(),
                HeuristicWeights.FromArray(ranked[0].Genes));
            history.Add(report);
            progress?.Report(report);

            if (generation + 1 == options.Generations)
            {
                break;
            }

            var next = ranked.Take(options.Elites).Select(c => (double[])c.Genes.Clone()).ToList();
            while (next.Count < options.PopulationSize)
            {
                next.Add(Child(Select(ranked, random), Select(ranked, random), options.MutationRate, random));
            }

            population = next;
        }

        // Pick the final champion from the last generation's top four using four times as many fresh games.
        var finalists = ranked.Take(4).Select(c => HeuristicWeights.FromArray(c.Genes)).ToArray();
        var validationSeed = options.Seed + 987_654_321;
        var validated = finalists
            .Select((w, i) => (
                Weights: w,
                Fitness: Fitness(
                    w,
                    finalists.Where((_, r) => r != i).ToArray(),
                    options.GamesPerCandidate * 4,
                    validationSeed,
                    options.MaxTurns,
                    new Random(validationSeed ^ i))))
            .OrderByDescending(v => v.Fitness)
            .First();
        return new EvolutionResult(validated.Weights, validated.Fitness, history);
    }

    /// <summary>Mean victory share for a candidate seated against the default heuristic, a random agent and a rival.</summary>
    public static double Fitness(
        HeuristicWeights candidate,
        IReadOnlyList<HeuristicWeights> rivals,
        int games,
        int seed,
        int maxTurns,
        Random random)
    {
        var points = 0.0;
        for (var game = 0; game < games; game++)
        {
            var seat = game % GameState.PlayerCount;
            var others = new IAgent[]
            {
                new HeuristicAgent(HeuristicWeights.Default, "baseline"),
                new RandomAgent(),
                new HeuristicAgent(rivals[random.Next(rivals.Count)], "rival"),
            };
            random.Shuffle(others);

            var agents = new IAgent[GameState.PlayerCount];
            agents[seat] = new HeuristicAgent(candidate, "candidate");
            var o = 0;
            for (var p = 0; p < GameState.PlayerCount; p++)
            {
                agents[p] ??= others[o++];
            }

            var final = GameRunner.Play(agents, seed + game, maxTurns);
            if (final.Winners.Contains(seat))
            {
                points += 1.0 / final.Winners.Count;
            }
        }

        return points / games;
    }

    private static double[] Select(List<(double Fitness, double[] Genes)> ranked, Random random)
    {
        // Binary tournament selection from the stronger half.
        var pool = Math.Max(2, ranked.Count / 2);
        var a = ranked[random.Next(pool)];
        var b = ranked[random.Next(pool)];
        return a.Fitness >= b.Fitness ? a.Genes : b.Genes;
    }

    private static double[] Child(double[] first, double[] second, double mutationRate, Random random)
    {
        var child = new double[HeuristicWeights.Count];
        for (var i = 0; i < child.Length; i++)
        {
            var value = random.NextDouble() < 0.5 ? first[i] : second[i];
            if (random.NextDouble() < mutationRate)
            {
                value += Gaussian(random) * 0.1 * (Max[i] - Min[i]);
            }

            child[i] = Math.Clamp(value, Min[i], Max[i]);
        }

        return child;
    }

    private static double Gaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
