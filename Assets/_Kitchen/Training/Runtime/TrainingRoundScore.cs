using System.Collections.Generic;

namespace Kitchen.Training
{
    public enum TrainingScoreItem { Sequence, Quality, Recognition, Response, Habits }

    // Independent per round. Identical errors at the same step only count once.
    public sealed class TrainingRoundScore
    {
        private static readonly int[] Maximum = { 30, 10, 15, 30, 15 };
        private static readonly int[] Penalty = { 3, 2, 5, 5, 3 };
        private readonly int[] points = (int[])Maximum.Clone();
        private readonly HashSet<(string Step, string Error)> recorded = new();
        private readonly List<string> corrections = new();

        public int this[TrainingScoreItem item] => points[(int)item];
        public int Cooking => points[0] + points[1];
        public int Safety => points[2] + points[3] + points[4];
        public int Total => Cooking + Safety;
        public int Stars => Total >= 90 ? 3 : Total >= 75 ? 2 : 1;
        public IReadOnlyList<string> Corrections => corrections;

        public bool Record(string step, string error, TrainingScoreItem item, string reason, int? deduction = null)
        {
            if (!recorded.Add((step, error))) return false;
            int index = (int)item;
            points[index] = System.Math.Max(0, points[index] - (deduction ?? Penalty[index]));
            corrections.Add(reason);
            return true;
        }

        public string Details()
        {
            return $"Cooking {Cooking}/40     Safety {Safety}/60     Total {Total}/100\n" +
                $"Sequence {points[0]}/30   Quality {points[1]}/10\n" +
                $"Recognition {points[2]}/15   Response {points[3]}/30   Habits {points[4]}/15";
        }
    }
}
