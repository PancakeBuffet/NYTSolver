using System.Threading.Tasks;

namespace NYTSolvers.Wordle
{
    public interface IWordleScanner
    {
        Task InitializeAsync();
        Task<GameState> ReadGameStateAsync();
    }
}