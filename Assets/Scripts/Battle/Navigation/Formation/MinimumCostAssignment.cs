using System;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Hungarian algorithm (Kuhn–Munkres, potentials form, O(n²·m)): assigns each of n rows to a distinct one of m ≥ n
    /// columns at minimum total cost. With straight-line distances as costs, no two assigned paths cross (any crossing
    /// pair could be swapped for a shorter total); with squared distances no two rows swap their order
    /// (<see cref="FormationLayout"/> uses these). Plan Ship_Speed_Planning_SIPP, R1.
    /// </summary>
    internal static class MinimumCostAssignment
    {
        /// <param name="cost">cost(row, column).</param>
        /// <param name="assignment">Filled with the column of each row (length ≥ rows).</param>
        public static void Solve(int rows, int columns, Func<int, int, double> cost, int[] assignment)
        {
            if (rows > columns) throw new ArgumentException("Every row needs its own column.", nameof(columns));
            // 1-based arrays; column 0 is the virtual start column.
            var rowPotential = new double[rows + 1];
            var columnPotential = new double[columns + 1];
            var columnRow = new int[columns + 1];
            var way = new int[columns + 1];
            var minimum = new double[columns + 1];
            var used = new bool[columns + 1];
            for (int row = 1; row <= rows; row++)
            {
                columnRow[0] = row;
                int column = 0;
                for (int j = 0; j <= columns; j++)
                {
                    minimum[j] = double.PositiveInfinity;
                    used[j] = false;
                }
                do
                {
                    used[column] = true;
                    int current = columnRow[column];
                    double delta = double.PositiveInfinity;
                    int next = 0;
                    for (int j = 1; j <= columns; j++)
                    {
                        if (used[j]) continue;
                        double reduced = cost(current - 1, j - 1) - rowPotential[current] - columnPotential[j];
                        if (reduced < minimum[j])
                        {
                            minimum[j] = reduced;
                            way[j] = column;
                        }
                        if (minimum[j] < delta)
                        {
                            delta = minimum[j];
                            next = j;
                        }
                    }
                    for (int j = 0; j <= columns; j++)
                    {
                        if (used[j])
                        {
                            rowPotential[columnRow[j]] += delta;
                            columnPotential[j] -= delta;
                        }
                        else
                        {
                            minimum[j] -= delta;
                        }
                    }
                    column = next;
                } while (columnRow[column] != 0);
                do
                {
                    int previous = way[column];
                    columnRow[column] = columnRow[previous];
                    column = previous;
                } while (column != 0);
            }
            for (int j = 1; j <= columns; j++)
            {
                if (columnRow[j] != 0) assignment[columnRow[j] - 1] = j - 1;
            }
        }
    }
}
