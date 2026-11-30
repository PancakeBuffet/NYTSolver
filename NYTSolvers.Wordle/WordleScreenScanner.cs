using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using Tesseract;
using Rect = OpenCvSharp.Rect;
using Size = System.Drawing.Size;

namespace NYTSolvers.Wordle
{
    public class WordleScreenScanner : IDisposable, IWordleScanner
    {
        public Rectangle? BoardRegion { get; private set; }
        public int GridRows { get; private set; } = 6;
        public int GridCols { get; private set; } = 5;
        public Size CapturedScreenSize { get; private set; }

        private TesseractEngine _ocr;

        // Wordle's known tile colors
        private static readonly (int r, int g, int b) Green = (106, 170, 100);
        private static readonly (int r, int g, int b) Yellow = (201, 180, 88);
        private static readonly (int r, int g, int b) Gray = (120, 124, 126);

        public WordleScreenScanner()
        {
            string tessdata = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tessdata");
            try
            {
                _ocr = new TesseractEngine(tessdata, "eng", EngineMode.LstmOnly);
                _ocr.SetVariable("tessedit_char_whitelist", "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
            }
            catch
            {
                _ocr = null; // OCR disabled; letters come back as '?'
            }
        }

        public Task InitializeAsync()
        {
            return Task.CompletedTask; // OpenCV doesn't need async initialization
        }

        public Task<GameState> ReadGameStateAsync()
        {
            return Task.Run(() =>
            {
                var screenBmp = CapturePrimaryScreen(out _);
                using (screenBmp)
                {
                    if (!TryDetectBoard(screenBmp)) return new GameState();
                    return ReadGameState(screenBmp);
                }
            });
        }
        public void Dispose() => _ocr?.Dispose();

        // ---------------- Screen capture ----------------
        public static Bitmap CapturePrimaryScreen(out Size screenSize)
        {
            var bounds = Screen.PrimaryScreen.Bounds;
            screenSize = bounds.Size;
            var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
            return bmp;
        }

        // ---------------- Board detection ----------------
        /// <summary>
        /// Scans the full screen for the Wordle tile grid and stores its bounding box.
        /// Returns true if a valid 5x6 (or similar) grid was found.
        /// </summary>
        public bool TryDetectBoard(Bitmap screenBmp)
        {
            BoardRegion = null;
            CapturedScreenSize = screenBmp.Size;

            using var screenMat = BitmapConverter.ToMat(screenBmp);
            using var gray = new Mat();
            Cv2.CvtColor(screenMat, gray, ColorConversionCodes.BGR2GRAY);

            using var binary = new Mat();
            Cv2.AdaptiveThreshold(
                gray, binary, 255,
                AdaptiveThresholdTypes.GaussianC,
                ThresholdTypes.BinaryInv,
                blockSize: 21, c: 5);

            Cv2.FindContours(binary, out var contours, out _,
                RetrievalModes.List, ContourApproximationModes.ApproxSimple);

            int minSide = (int)(screenBmp.Width * 0.015);
            int maxSide = (int)(screenBmp.Width * 0.150);

            var candidates = new List<Rect>();
            foreach (var c in contours)
            {
                var r = Cv2.BoundingRect(c);
                if (r.Width < minSide || r.Width > maxSide) continue;
                if (r.Height < minSide || r.Height > maxSide) continue;

                double aspect = (double)r.Width / r.Height;
                if (aspect < 0.8 || aspect > 1.25) continue;

                double fill = Cv2.ContourArea(c) / (double)(r.Width * r.Height);
                if (fill < 0.15) continue;

                candidates.Add(r);
            }

            if (candidates.Count < 5) return false;

            var tiles = new List<Rect>();
            foreach (var s in candidates.OrderByDescending(r => (long)r.Width * r.Height))
            {
                bool dup = tiles.Any(d =>
                    Math.Abs(d.X - s.X) < s.Width * 0.5 &&
                    Math.Abs(d.Y - s.Y) < s.Height * 0.5 &&
                    Math.Abs(d.Width - s.Width) < s.Width * 0.5);
                if (!dup) tiles.Add(s);
            }

            if (tiles.Count < 5) return false;

            var sortedW = tiles.Select(t => t.Width).OrderBy(w => w).ToList();
            var sortedH = tiles.Select(t => t.Height).OrderBy(h => h).ToList();
            int medW = sortedW[sortedW.Count / 2];
            int medH = sortedH[sortedH.Count / 2];

            var clean = tiles.Where(t =>
                Math.Abs(t.Width - medW) < medW * 0.4 &&
                Math.Abs(t.Height - medH) < medH * 0.4).ToList();

            if (clean.Count < 5) return false;

            clean.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            var rowGroups = new List<List<Rect>>();
            foreach (var t in clean)
            {
                var row = rowGroups.FirstOrDefault(r => Math.Abs(r[0].Y - t.Y) < medH * 0.6);
                if (row == null) { row = new List<Rect>(); rowGroups.Add(row); }
                row.Add(t);
            }

            var boardRows = rowGroups.OrderByDescending(r => r.Count).Take(6).OrderBy(r => r[0].Y).ToList();

            // THE FIX: Require at least 4 rows to confirm it's actually a Wordle board
            if (boardRows.Count < 4) return false;

            var finalTiles = new List<Rect>();
            foreach (var row in boardRows)
            {
                var rowTiles = row.OrderBy(t => t.X).Take(5).ToList();
                // THE FIX: Require at least 4 tiles per row
                if (rowTiles.Count < 4) return false;
                finalTiles.AddRange(rowTiles);
            }

            GridRows = 6;
            GridCols = 5;

            int minX = finalTiles.Min(r => r.X);
            int minY = finalTiles.Min(r => r.Y);
            int maxX = finalTiles.Max(r => r.X + r.Width);

            int rowDist = Math.Abs(boardRows[1][0].Y - boardRows[0][0].Y);
            int totalHeight = rowDist * 6;
            int maxY = minY + totalHeight;

            // THE FIX: Check the aspect ratio. Wordle is a tall rectangle, not wide.
            double width = maxX - minX;
            double height = maxY - minY;
            double overallAspect = width / height;

            if (overallAspect < 0.6 || overallAspect > 1.1) return false;

            BoardRegion = new Rectangle(minX, minY, maxX - minX, maxY - minY);
            return true;
        }

        public void ResetDetection() => BoardRegion = null;

        // ---------------- Reading the board ----------------
        public GameState ReadGameState(Bitmap screenBmp)
        {
            var state = new GameState();
            if (BoardRegion == null) return state;

            var region = BoardRegion.Value;
            double tileW = (double)region.Width / GridCols;
            double tileH = (double)region.Height / GridRows;

            for (int row = 0; row < GridRows && row < 6; row++)
            {
                var guessRow = new GuessRow();
                bool rowIsEmpty = true;

                for (int col = 0; col < GridCols && col < 5; col++)
                {
                    int x = region.X + (int)(col * tileW);
                    int y = region.Y + (int)(row * tileH);
                    int w = (int)tileW;
                    int h = (int)tileH;

                    // THE FIX: Crop the center 60% of the tile. 
                    // This avoids the white gaps between tiles entirely.
                    int cropW = (int)(w * 0.75);
                    int cropH = (int)(h * 0.75);
                    int cropX = x + (w - cropW) / 2;
                    int cropY = y + (h - cropH) / 2;

                    if (cropX < 0 || cropY < 0 || cropX + cropW > screenBmp.Width || cropY + cropH > screenBmp.Height)
                        continue;

                    using var tile = screenBmp.Clone(new Rectangle(cropX, cropY, cropW, cropH), PixelFormat.Format24bppRgb);

                    Color bg = SampleBackgroundColor(tile);

                    if (IsEmpty(bg))
                    {
                        guessRow.Letters[col] = '\0';
                        guessRow.Results[col] = LetterResult.Absent;
                        continue;
                    }

                    rowIsEmpty = false;
                    guessRow.Results[col] = ClassifyColor(bg);
                    guessRow.Letters[col] = OcrLetter(tile);
                }

                state.Guesses.Add(guessRow);

                // THE FIX: Only break if we find an empty row AFTER the first row
                if (rowIsEmpty && row > 0) break;
            }

            return state;
        }

        // ---------------- Color helpers ----------------
        /// <summary>
        /// Averages pixels from the tile's corners so the white centered letter
        /// doesn't skew the background color measurement.
        /// </summary>
        private static Color SampleBackgroundColor(Bitmap tile)
        {
            // Sample the middle of the four edges of the cropped tile.
            // This completely avoids the central letter AND the white borders.
            int offsetX = Math.Max(2, tile.Width / 10);
            int offsetY = Math.Max(2, tile.Height / 10);

            var p1 = tile.GetPixel(tile.Width / 2, offsetY); // Top center
            var p2 = tile.GetPixel(tile.Width / 2, tile.Height - 1 - offsetY); // Bottom center
            var p3 = tile.GetPixel(offsetX, tile.Height / 2); // Left center
            var p4 = tile.GetPixel(tile.Width - 1 - offsetX, tile.Height / 2); // Right center

            int r = (p1.R + p2.R + p3.R + p4.R) / 4;
            int g = (p1.G + p2.G + p3.G + p4.G) / 4;
            int b = (p1.B + p2.B + p3.B + p4.B) / 4;

            return Color.FromArgb(r, g, b);
        }

        private static bool IsEmpty(Color bg)
        {
            // Unfilled tiles are essentially white
            return bg.R > 210 && bg.G > 210 && bg.B > 210;
        }

        private static LetterResult ClassifyColor(Color c)
        {
            // Nearest-neighbor against the three known Wordle colors
            double dGreen = Dist2(c, Green);
            double dYellow = Dist2(c, Yellow);
            double dGray = Dist2(c, Gray);

            if (dGreen <= dYellow && dGreen <= dGray) return LetterResult.Correct;
            if (dYellow <= dGray) return LetterResult.Present;
            return LetterResult.Absent;
        }

        private static double Dist2(Color c, (int r, int g, int b) t)
        {
            int dr = c.R - t.r, dg = c.G - t.g, db = c.B - t.b;
            return dr * dr + dg * dg + db * db;
        }

        // ---------------- OCR ----------------
        private char OcrLetter(Bitmap tile)
        {
            if (_ocr == null) return '?';

            using var mat = BitmapConverter.ToMat(tile);
            using var gray = new Mat();
            Cv2.CvtColor(mat, gray, ColorConversionCodes.BGR2GRAY);

            // Lowered threshold to 180. This safely turns all background colors (Gray, Yellow, Green) 
            // to black, while keeping the pure white letter (255) visible.
            using var mask = new Mat();
            Cv2.Threshold(gray, mask, 180, 255, ThresholdTypes.Binary);

            using var inverted = new Mat();
            Cv2.BitwiseNot(mask, inverted);

            // Add 30px of padding
            using var padded = new Mat();
            Cv2.CopyMakeBorder(inverted, padded, 30, 30, 30, 30,
                BorderTypes.Constant, Scalar.White);

            // Scale up by 3x (Tesseract loves big letters)
            using var resized = new Mat();
            Cv2.Resize(padded, resized, new OpenCvSharp.Size(padded.Width * 3, padded.Height * 3), 0, 0, InterpolationFlags.Cubic);

            using var bmp = BitmapConverter.ToBitmap(resized);

            using var page = _ocr.Process(bmp, PageSegMode.SingleWord);
            string text = page.GetText()?.Trim().ToUpperInvariant() ?? "";

            text = new string(text.Where(char.IsLetter).ToArray());

            if (text.Length == 0) return '?';
            return text[0];
        }
    }
}