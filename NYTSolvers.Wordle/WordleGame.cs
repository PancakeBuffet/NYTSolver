using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using NYTSolvers.Core.Interfaces;

namespace NYTSolvers.Wordle
{
    public class WordleGame : IGameState
    {
        // ---------------- Solver state ----------------
        private char?[] pattern = { null, null, null, null, null };
        private List<char> absentLetters = new List<char>();
        private List<char> presentLetters = new List<char>();
        private Dictionary<int, HashSet<char>> notAtPosition = new Dictionary<int, HashSet<char>>();
        private string _myGuess;
        private int _openerIndex = 0;
        private readonly List<string> possibleWords = new List<string>();

        private static readonly string[] GoodOpeners =
            { "SLATE", "CRANE", "TRACE", "SLANT", "AUDIO", "SALET", "ADIEU" };

        // ---------------- Perception ----------------
        //private readonly WordleScreenScanner _scanner;
        //private readonly WordleHtmlScanner _scanner;
        private readonly IWordleScanner _scanner;
        private bool _isInitialized = false;
        private bool _isProcessing = false;
        private readonly SuggestionOverlay _overlay;

        private int _lastProcessedRowCount = 0;
        private bool _boardDetected = false;

        // ---------------- Constructor ----------------
        public WordleGame(IWordleScanner scanner)
        {
            //string jsonFilePath = "https://raw.githubusercontent.com/stuartpb/wordles/refs/heads/main/wordles.json";
            string jsonFilePath = "https://raw.githubusercontent.com/tabatkins/wordle-list/main/words";
            _scanner = scanner;
            /*try
            {
                string jsonContent = new HttpClient().GetStringAsync(jsonFilePath).Result;
                var deserialized = JsonSerializer.Deserialize<List<string>>(jsonContent);
                if (deserialized != null)
                    possibleWords.AddRange(deserialized);
            }*/
            try
            {
                string textContent = new HttpClient().GetStringAsync(jsonFilePath).Result;
                var words = textContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                possibleWords.AddRange(words);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading possible words: {ex.Message}");
            }

            //_scanner = new WordleScreenScanner();
            _scanner = new WordleHtmlScanner();
            _overlay = new SuggestionOverlay();
            _overlay.Show();

            // Report the detected screen size once at startup
            var bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            _overlay.UpdateSuggestion("-----");
            _overlay.UpdateStatus(
                $"Screen: {bounds.Width}x{bounds.Height}\n" +
                $"Looking for Wordle board...");
        }

        // ---------------- IGameState ----------------
        public bool IsSolved { get; private set; } = false;
        public List<string> printThing() => possibleWords;
        public string GetStateRepresentation() =>
            $"Pattern: {string.Join("", pattern.Select(p => p ?? '_'))}";

        // ---------------- Main tick ----------------
        //public void ProcessScreen()
        //{
        //    try
        //    {
        //        //var screenBmp = WordleScreenScanner.CapturePrimaryScreen(out var size);
        //        var screenBmp = WordleHtmlScanner.CapturePrimaryScreen(out var size);

        //        using (screenBmp)
        //        {
        //            // Phase 1: wait for the grid to appear
        //            if (!_boardDetected)
        //            {
        //                if (!_scanner.TryDetectBoard(screenBmp))
        //                {
        //                    _overlay.UpdateStatus(
        //                        $"Screen: {size.Width}x{size.Height}\n" +
        //                        "Waiting for Wordle board...");
        //                    return;
        //                }

        //                _boardDetected = true;
        //                try {
        //                    _overlay.UpdateStatus(
        //                    $"Board found: {_scanner.BoardRegion.Value.Width}x{_scanner.BoardRegion.Value.Height}\n" +
        //                    $"Reading letters...");
        //                }
        //                catch(Exception ex)
        //                {
        //                    _overlay.UpdateStatus($"Error: {ex.Message}");
        //                }

        //            }

        //            // Phase 2: read the board
        //            var observed = _scanner.ReadGameState(screenBmp);

        //            // If reading failed (e.g. window moved), try re-detecting
        //            if (observed.Guesses.All(g => g.Letters.All(c => c == '\0')))
        //            {
        //                _scanner.ResetDetection();
        //                _boardDetected = false;
        //                return;
        //            }

        //            int completedRows = observed.Guesses.Count(
        //                g => g.Letters.All(c => c != '\0'));

        //            if (completedRows == _lastProcessedRowCount && _lastProcessedRowCount > 0)
        //                return; // nothing new

        //            _lastProcessedRowCount = completedRows;

        //            RebuildConstraintsFromState(observed);

        //            // Solved?
        //            var lastRow = observed.Guesses.LastOrDefault(
        //                g => g.Letters.All(c => c != '\0'));

        //            if (lastRow != null &&
        //                lastRow.Results.All(r => r == LetterResult.Correct))
        //            {
        //                IsSolved = true;
        //                _overlay.UpdateSuggestion(new string(lastRow.Letters));
        //                _overlay.UpdateStatus("Solved! 🎉");
        //                return;
        //            }

        //            string suggestion = makeGuess();
        //            _overlay.UpdateSuggestion(suggestion);

        //            // Format the yellow and gray letters for the UI
        //            string yellowLetters = string.Join(", ", presentLetters.OrderBy(x => x));
        //            string grayLetters = string.Join(", ", absentLetters.OrderBy(x => x));

        //            _overlay.UpdateStatus(
        //                $"Screen: {size.Width}x{size.Height}\n" +
        //                $"Rows read: {completedRows}\n" +
        //                $"Pattern: {string.Join("", pattern.Select(p => p ?? '_'))}\n" +
        //                $"Yellow: {yellowLetters}\n" +
        //                $"Gray: {grayLetters}");
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        _overlay.UpdateStatus($"Scanner error: {ex.Message}");
        //    }
        //}
        public async void ProcessScreen()
        {
            // PREVENT MULTIPLE CLICKS/TIMER TICKS FROM OVERLAPPING
            if (_isProcessing) return;
            _isProcessing = true;

            try
            {
                // 1. Initialize the browser on the first run
                if (!_isInitialized)
                {
                    _overlay.UpdateStatus("Launching Playwright browser...\n(First run can take 10-15 seconds)");
                    await _scanner.InitializeAsync();
                    _isInitialized = true;
                }

                // 2. Read the state directly from the HTML
                var observed = await _scanner.ReadGameStateAsync();

                int completedRows = observed.Guesses.Count;

                if (completedRows == _lastProcessedRowCount && _lastProcessedRowCount > 0)
                    return; // nothing new

                _lastProcessedRowCount = completedRows;

                RebuildConstraintsFromState(observed);

                // Solved?
                var lastRow = observed.Guesses.LastOrDefault();

                if (lastRow != null && lastRow.Results.All(r => r == LetterResult.Correct))
                {
                    IsSolved = true;
                    _overlay.UpdateSuggestion(new string(lastRow.Letters));
                    _overlay.UpdateStatus("Solved! 🎉");
                    return;
                }

                string suggestion = makeGuess();
                _overlay.UpdateSuggestion(suggestion);

                string yellowLetters = string.Join(", ", presentLetters.OrderBy(x => x));
                string grayLetters = string.Join(", ", absentLetters.OrderBy(x => x));

                _overlay.UpdateStatus(
                    $"Rows read: {completedRows}\n" +
                    $"Pattern: {string.Join("", pattern.Select(p => p ?? '_'))}\n" +
                    $"Yellow: {yellowLetters}\n" +
                    $"Gray: {grayLetters}");
            }
            catch (Exception ex)
            {
                _overlay.UpdateStatus($"HTML Scraper error: {ex.Message}");
            }
            finally
            {
                // RELEASE THE LOCK SO THE NEXT TICK CAN RUN
                _isProcessing = false;
            }
        }

        // ---------------- Rebuild from screen state ----------------
        private void RebuildConstraintsFromState(GameState state)
        {
            pattern = new char?[5];
            absentLetters.Clear();
            presentLetters.Clear();
            notAtPosition.Clear();

            foreach (var row in state.Guesses)
            {
                if (row.Letters.Any(c => c == '\0')) continue;

                // Instead of skipping the row, we check letter by letter inside UpdateConstraints
                // (We will pass the row even if it has a '?')
                UpdateConstraints(new string(row.Letters), row.Results);
            }
        }

        // ---------------- Constraints ----------------
        private bool MatchesConstraints(string word)
        {
            word = word.ToUpper();
            if (word.Length != 5) return false;

            for (int i = 0; i < pattern.Length; i++)
                if (pattern[i] != null && word[i] != pattern[i])
                    return false;

            for (int i = 0; i < 5; i++)
                if (notAtPosition.TryGetValue(i, out var excluded) && excluded.Contains(word[i]))
                    return false;

            foreach (var c in presentLetters)
                if (!word.Contains(c)) return false;

            foreach (var c in absentLetters)
                if (word.Contains(c)) return false;

            return true;
        }

        private void UpdateConstraints(string guess, LetterResult[] results)
        {
            guess = guess.ToUpper();

            var lettersInWord = new HashSet<char>();
            for (int i = 0; i < 5; i++)
                if (results[i] == LetterResult.Correct || results[i] == LetterResult.Present)
                    lettersInWord.Add(guess[i]);

            for (int i = 0; i < 5; i++)
            {
                char c = guess[i];
                // ADD THIS LINE: If OCR failed for this letter, skip it but keep processing the rest
                if (c == '?') continue;
                switch (results[i])
                {
                    case LetterResult.Correct:
                        pattern[i] = c;
                        absentLetters.Remove(c);
                        //if (!presentLetters.Contains(c)) presentLetters.Add(c);
                        if (presentLetters.Contains(c)) presentLetters.Remove(c);
                        break;

                    case LetterResult.Present:
                        absentLetters.Remove(c);
                        if (!presentLetters.Contains(c)) presentLetters.Add(c);
                        AddNotAtPosition(i, c);
                        break;

                    case LetterResult.Absent:
                        if (!lettersInWord.Contains(c) && !absentLetters.Contains(c))
                            absentLetters.Add(c);
                        AddNotAtPosition(i, c);
                        break;
                }
            }
        }

        public string GetNextGuess(GameState state, List<string> allWords)
        {
            // 1. Start with all possible words
            var possibleWords = allWords.ToList();

            // 2. Loop through every row the scanner found
            foreach (var row in state.Guesses)
            {
                // Skip empty rows
                if (row.Letters[0] == '\0') continue;

                // 3. Filter the words based on this row's colors
                possibleWords = possibleWords.Where(word => IsWordValid(word, row)).ToList();
            }

            // 4. Return the first valid word (or a random one if you want)
            return possibleWords.FirstOrDefault() ?? "CRANE";
        }

        private bool IsWordValid(string word, GuessRow row)
        {
            for (int i = 0; i < 5; i++)
            {
                char c = row.Letters[i];
                if (c == '\0') continue;

                if (row.Results[i] == LetterResult.Correct)
                {
                    // GREEN: The letter MUST be in this exact spot
                    if (word[i] != c) return false;
                }
                else if (row.Results[i] == LetterResult.Present)
                {
                    // YELLOW: The letter MUST be in the word, but NOT in this spot
                    if (word[i] == c) return false;
                    if (!word.Contains(c)) return false;
                }
                else if (row.Results[i] == LetterResult.Absent)
                {
                    // GRAY: The letter must NOT be in the word (unless it's Green/Yellow elsewhere in the row)
                    bool isLetterElsewhere = false;
                    for (int j = 0; j < 5; j++)
                    {
                        if (row.Letters[j] == c && row.Results[j] != LetterResult.Absent)
                        {
                            isLetterElsewhere = true;
                            break;
                        }
                    }

                    if (!isLetterElsewhere && word.Contains(c)) return false;
                }
            }
            return true;
        }
        private void AddNotAtPosition(int position, char c)
        {
            if (!notAtPosition.TryGetValue(position, out var set))
            {
                set = new HashSet<char>();
                notAtPosition[position] = set;
            }
            set.Add(c);
        }

        // ---------------- Guess ----------------
        public string makeGuess()
        {
            if (pattern.All(p => p == null)
                && presentLetters.Count == 0
                && absentLetters.Count == 0
                && notAtPosition.Count == 0)
            {
                _openerIndex = (_openerIndex++) % GoodOpeners.Length;
                return _myGuess = GoodOpeners[_openerIndex];
            }

            var candidates = possibleWords.Where(MatchesConstraints).ToList();

            if (candidates.Count == 0)
                throw new InvalidOperationException("No words match the current constraints.");

            if (candidates.Count == 1)
                return _myGuess = candidates[0].ToUpper();

            string bestWord = candidates[0];
            int bestWorstCase = int.MaxValue;

            foreach (var guess in candidates)
            {
                var buckets = new Dictionary<string, int>();
                foreach (var candidate in candidates)
                {
                    string key = ScorePattern(guess, candidate);
                    buckets[key] = buckets.TryGetValue(key, out var n) ? n + 1 : 1;
                }

                int worstCase = buckets.Values.Max();
                if (worstCase < bestWorstCase)
                {
                    bestWorstCase = worstCase;
                    bestWord = guess;
                }
            }

            return _myGuess = bestWord.ToUpper();
        }

        // ---------------- Scoring ----------------
        private static string ScorePattern(string guess, string answer)
        {
            var results = new char[5];
            var remaining = answer.ToCharArray();

            for (int i = 0; i < 5; i++)
                if (guess[i] == remaining[i]) { results[i] = 'C'; remaining[i] = '\0'; }

            for (int i = 0; i < 5; i++)
            {
                if (results[i] == 'C') continue;
                int idx = Array.IndexOf(remaining, guess[i]);
                if (idx >= 0) { results[i] = 'P'; remaining[idx] = '\0'; }
                else results[i] = 'A';
            }

            return new string(results);
        }

        // ---------------- Manual eval (kept for tests) ----------------
        public LetterResult[] EvaluateGuess(string guess, string answer)
        {
            guess = guess.ToUpper();
            answer = answer.ToUpper();
            if (guess.Length != 5) throw new ArgumentException("Guess must be 5 letters.");

            string scored = ScorePattern(guess, answer);
            var results = new LetterResult[5];
            for (int i = 0; i < 5; i++)
                results[i] = scored[i] switch
                {
                    'C' => LetterResult.Correct,
                    'P' => LetterResult.Present,
                    _ => LetterResult.Absent
                };

            UpdateConstraints(guess, results);
            if (results.All(r => r == LetterResult.Correct)) IsSolved = true;
            return results;
        }
    }
}