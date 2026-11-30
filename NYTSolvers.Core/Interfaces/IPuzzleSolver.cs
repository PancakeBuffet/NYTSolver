using System;
using System.Collections.Generic;
using System.Text;

namespace NYTSolvers.Core.Interfaces
{
    public interface IPuzzleSolver<TInput, TOutput>
    {
        TOutput Solve(TInput input);
    }
}
