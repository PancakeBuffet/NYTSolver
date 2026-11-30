using System;
using System.Collections.Generic;
using System.Text;

namespace NYTSolvers.Wordle
{
    public enum LetterResult
    {
        Absent,   // Gray (Letter is not in the word at all)
        Present,  // Yellow (Letter is in the word, but in the wrong spot)
        Correct   // Green (Letter is in the word and in the right spot)
    }
    public class GameState
    {
        public List<GuessRow> Guesses { get; set; } = new List<GuessRow>();
    }

    public class GuessRow
    {
        public char[] Letters { get; set; } = new char[5];
        public LetterResult[] Results { get; set; } = new LetterResult[5];
    }
}