using System;
using System.Collections.Generic;
using System.Text;

namespace NYTSolvers.Core.Interfaces
{
    public interface IGameState
    {
        bool IsSolved { get; }
        string GetStateRepresentation(); // Useful for logging and debugging later
    }
}
