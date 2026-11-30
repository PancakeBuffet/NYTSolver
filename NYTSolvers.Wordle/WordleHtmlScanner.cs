using System;
using System.Threading.Tasks;
using Microsoft.Playwright;

namespace NYTSolvers.Wordle
{
    public class WordleHtmlScanner : IWordleScanner
    {
        private IBrowser _browser;
        private IPage _page;

        public async Task InitializeAsync()
        {
            var playwright = await Playwright.CreateAsync();

            _browser = await playwright.Chromium.LaunchAsync(new()
            {
                Headless = false,
                Args = new[] { "--start-maximized" }
            });

            // FIX: Let the viewport match the actual window size instead of forcing 1920x1080
            _page = await _browser.NewPageAsync();

            // FIX: Block common ad networks so the NYT ads never load!
            await _page.RouteAsync("**/*", async route =>
            {
                var url = route.Request.Url;
                if (url.Contains("doubleclick") || url.Contains("adservice") ||
                    url.Contains("googlesyndication") || url.Contains("amazon-adsystem") ||
                    url.Contains("adsystem"))
                {
                    await route.AbortAsync();
                }
                else
                {
                    await route.ContinueAsync();
                }
            });

            await _page.GotoAsync("https://www.nytimes.com/games/wordle/index.html");

            await Task.Delay(2000);

            // Press Escape to close any lingering popups
            await _page.Keyboard.PressAsync("Escape");

            // Close the "How to Play" popup
            try
            {
                var closeButton = _page.Locator("button[aria-label='Close']");
                if (await closeButton.CountAsync() > 0)
                    await closeButton.First.ClickAsync();
            }
            catch { /* Ignore if no popup */ }
        }

        public async Task<GameState> ReadGameStateAsync()
        {
            var state = new GameState();

            // Grab all 30 tiles from the board
            var tiles = await _page.Locator("[data-testid='tile']").AllAsync();

            for (int row = 0; row < 6; row++)
            {
                var guessRow = new GuessRow();
                bool rowHasContent = false;
                bool rowIsReady = true;

                for (int col = 0; col < 5; col++)
                {
                    int index = (row * 5) + col;
                    if (index >= tiles.Count) break;

                    var tile = tiles[index];
                    var text = await tile.InnerTextAsync();

                    // Get both the state and the animation status
                    var dataState = (await tile.GetAttributeAsync("data-state"))?.ToLowerInvariant();
                    var animation = await tile.GetAttributeAsync("data-animation");

                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        rowHasContent = true;
                        guessRow.Letters[col] = char.ToUpper(text[0]);

                        // If the tile is still flipping, the row is NOT ready to be read
                        if (animation != "idle" || dataState == "tbd" || dataState == "empty")
                        {
                            rowIsReady = false;
                        }

                        // Parse the exact HTML states
                        guessRow.Results[col] = dataState switch
                        {
                            "correct" => LetterResult.Correct,
                            "present" => LetterResult.Present,
                            "absent" => LetterResult.Absent,
                            _ => LetterResult.Absent
                        };
                    }
                    else
                    {
                        guessRow.Letters[col] = '\0';
                        guessRow.Results[col] = LetterResult.Absent;
                    }
                }

                if (rowHasContent && !rowIsReady)
                {
                    // The row is filled, but the tiles are still flipping. 
                    // Stop reading and wait for the next timer tick.
                    break;
                }
                else if (rowHasContent && rowIsReady)
                {
                    state.Guesses.Add(guessRow);
                }
                else
                {
                    break; // Empty row, stop reading
                }
            }

            return state;
        }
    }
}