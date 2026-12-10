
using Microsoft.Win32;
using SignalProcessing.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SignalGenerator.App
{
    public partial class MainWindow : Window
    {
        private readonly List<SingleChannelSignal> _signals =
            new List<SingleChannelSignal>();

        private readonly List<OutOfRangeEventArgs> _detectedRanges =
            new List<OutOfRangeEventArgs>();

        private readonly Random _random = new Random();

        public MainWindow()
        {
            InitializeComponent();
        }

        #region Проверка входных данных

        private bool TryParseDouble(
            TextBox box,
            out double value,
            string message)
        {
            if (double.TryParse(
                box.Text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value) &&
                !double.IsNaN(value) &&
                !double.IsInfinity(value))
            {
                return true;
            }

            MessageBox.Show(message, "Ошибка ввода");
            return false;
        }

        private bool TryParseInt(
            TextBox box,
            out int value,
            string message)
        {
            if (int.TryParse(
                box.Text,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value) &&
                value > 0)
            {
                return true;
            }

            MessageBox.Show(message, "Ошибка ввода");
            return false;
        }

        private bool TryGetBaseParameters(
            out double length,
            out int sampleRate)
        {
            length = 0;
            sampleRate = 0;

            if (!TryParseDouble(
                LengthBox,
                out length,
                "Некорректная длительность"))
            {
                return false;
            }

            if (!TryParseInt(
                SampleRateBox,
                out sampleRate,
                "Некорректная частота"))
            {
                return false;
            }

            if (length <= 0 ||
                length * sampleRate > 10000000)
            {
                MessageBox.Show("Некорректная длительность сигнала.");
                return false;
            }

            return true;
        }

        #endregion

        #region Работа с сигналами и графиком

        private void AddSignal(SingleChannelSignal signal)
        {
            _signals.Add(signal);
            _detectedRanges.Clear();

            RedrawPlot();
        }

        private void RedrawPlot()
        {
            WpfPlot1.Plot.Clear();

            foreach (SingleChannelSignal signal in _signals)
            {
                double[] values = signal.Data
                    .Select(value => (double)value)
                    .ToArray();

                WpfPlot1.Plot.AddSignal(
                    values,
                    sampleRate: signal.Frequency);
            }

            // Определяем границы графика для отображения разметки.
            List<SingleChannelSignal> nonEmptySignals = _signals
                .Where(signal => signal.Data.Length > 0)
                .ToList();

            double yMin = -1;
            double yMax = 1;

            if (nonEmptySignals.Count > 0)
            {
                yMin = nonEmptySignals.Min(
                    signal => signal.Data.Min());

                yMax = nonEmptySignals.Max(
                    signal => signal.Data.Max());

                double padding = Math.Max(
                    (yMax - yMin) * 0.1,
                    0.1);

                yMin -= padding;
                yMax += padding;
            }

            foreach (OutOfRangeEventArgs range in _detectedRanges)
            {
                WpfPlot1.Plot.AddRectangle(
                    range.StartTime,
                    range.EndTime,
                    yMin,
                    yMax);
            }

            WpfPlot1.Plot.AxisAuto();
            WpfPlot1.Refresh();
        }

        #endregion

        #region Генерация сигналов

        // Генерация синусоиды

        private void Sin_Click(object sender, RoutedEventArgs e)
        {
            double length;
            int sampleRate;

            if (!TryGetBaseParameters(
                out length,
                out sampleRate))
            {
                return;
            }

            double period;
            double phase;
            double amplitude;

            if (!TryParseDouble(PeriodBox, out period, "Период") ||
                !TryParseDouble(PhaseBox, out phase, "Фаза") ||
                !TryParseDouble(AmplitudeBox, out amplitude, "Амплитуда"))
            {
                return;
            }

            if (period <= 0)
            {
                MessageBox.Show("Период должен быть больше нуля.");
                return;
            }

            int count = (int)(length * sampleRate);
            float[] values = new float[count];

            for (int i = 0; i < count; i++)
            {
                double t = i / (double)sampleRate;

                values[i] = (float)(
                    amplitude *
                    Math.Sin(2 * Math.PI * (t + phase) / period));
            }

            AddSignal(new SingleChannelSignal(
                values,
                sampleRate));
        }

        // Генерация прямой

        private void Line_Click(object sender, RoutedEventArgs e)
        {
            double length;
            int sampleRate;

            if (!TryGetBaseParameters(
                out length,
                out sampleRate))
            {
                return;
            }

            double k;
            double b;

            if (!TryParseDouble(KBox, out k, "Коэффициент k") ||
                !TryParseDouble(BBox, out b, "Свободный член b"))
            {
                return;
            }

            int count = (int)(length * sampleRate);
            float[] values = new float[count];

            for (int i = 0; i < count; i++)
            {
                double x = i / (double)sampleRate;
                values[i] = (float)(k * x + b);
            }

            AddSignal(new SingleChannelSignal(
                values,
                sampleRate));
        }

        // Генерация белого шума

        private void Noise_Click(object sender, RoutedEventArgs e)
        {
            double length;
            int sampleRate;

            if (!TryGetBaseParameters(
                out length,
                out sampleRate))
            {
                return;
            }

            double range;

            if (!TryParseDouble(
                NoiseRangeBox,
                out range,
                "Размах шума"))
            {
                return;
            }

            if (range <= 0)
            {
                MessageBox.Show("Размах должен быть положительным.");
                return;
            }

            int count = (int)(length * sampleRate);
            float[] values = new float[count];

            for (int i = 0; i < count; i++)
            {
                values[i] = (float)(
                    (_random.NextDouble() * 2 - 1) * range);
            }

            AddSignal(new SingleChannelSignal(
                values,
                sampleRate));
        }

        #endregion

        #region Операции над сигналами

        // Суммирование сигналов через библиотеку SignalProcessing.Core

        private void SumSignals_Click(object sender, RoutedEventArgs e)
        {
            if (_signals.Count < 2)
            {
                MessageBox.Show("Нужно минимум два сигнала.");
                return;
            }

            try
            {
                SingleChannelSignal result =
                    SignalOperations.Sum(_signals);

                AddSignal(result);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось суммировать сигналы:\n" + ex.Message,
                    "Ошибка суммирования",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // Склеивание сигналов через библиотеку SignalProcessing.Core

        private void ConcatSignals_Click(object sender, RoutedEventArgs e)
        {
            if (_signals.Count < 2)
            {
                MessageBox.Show("Нужно минимум два сигнала.");
                return;
            }

            try
            {
                SingleChannelSignal result =
                    SignalOperations.Concat(_signals);

                AddSignal(result);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось склеить сигналы:\n" + ex.Message,
                    "Ошибка склеивания",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        #endregion

        #region Удаление и сброс

        private void RemoveLast_Click(object sender, RoutedEventArgs e)
        {
            if (_signals.Count == 0)
                return;

            _signals.RemoveAt(_signals.Count - 1);
            _detectedRanges.Clear();

            RedrawPlot();
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            _signals.Clear();
            _detectedRanges.Clear();

            RedrawPlot();
        }

        #endregion

        #region Сохранение и загрузка сигнала

        // Сохранение последнего сигнала

        private void SaveLast_Click(object sender, RoutedEventArgs e)
        {
            if (_signals.Count == 0)
            {
                MessageBox.Show("Нет сигналов для сохранения.");
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "CSV файл (*.csv)|*.csv",
                FileName = "Signal",
                DefaultExt = "csv"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    SingleChannelSignalWriter.Write(
                        _signals.Last(),
                        dialog.FileName);

                    MessageBox.Show("Сигнал сохранён.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Ошибка сохранения: " + ex.Message);
                }
            }
        }

        // Загрузка сигнала

        private void Load_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Filter = "CSV файл (*.csv)|*.csv",
                CheckFileExists = true
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    SingleChannelSignal signal =
                        SingleChannelSignalReader.Read(
                            dialog.FileName);

                    AddSignal(signal);

                    MessageBox.Show("Сигнал загружен.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Ошибка загрузки: " + ex.Message);
                }
            }
        }

        #endregion

        #region Офлайн-фильтрация

        private void OfflineFilter_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_signals.Count == 0)
            {
                MessageBox.Show("Нет сигналов.");
                return;
            }

            int windowSize;

            if (!TryParseInt(
                FilterWindowBox,
                out windowSize,
                "Размер окна"))
            {
                return;
            }

            if (windowSize % 2 == 0)
            {
                MessageBox.Show(
                    "Размер окна должен быть нечётным.");
                return;
            }

            try
            {
                SingleChannelSignal last = _signals.Last();

                float[] filtered = OfflineFilter.Filter(
                    last.Data,
                    windowSize);

                AddSignal(new SingleChannelSignal(
                    filtered,
                    last.Frequency));
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Ошибка офлайн-фильтрации: " + ex.Message);
            }
        }

        #endregion

        #region Онлайн-фильтрация

        private void OnlineFilter_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_signals.Count == 0)
            {
                MessageBox.Show("Нет сигналов.");
                return;
            }

            int windowSize;

            if (!TryParseInt(
                FilterWindowBox,
                out windowSize,
                "Размер окна"))
            {
                return;
            }

            try
            {
                SingleChannelSignal last = _signals.Last();

                OnlineFilter filter =
                    new OnlineFilter(windowSize);

                List<float> output = new List<float>();

                const int chunkSize = 7;

                for (int i = 0; i < last.Data.Length; i += chunkSize)
                {
                    int count = Math.Min(
                        chunkSize,
                        last.Data.Length - i);

                    float[] chunk = new float[count];

                    Array.Copy(
                        last.Data,
                        i,
                        chunk,
                        0,
                        count);

                    output.AddRange(filter.Filter(chunk));
                }

                AddSignal(new SingleChannelSignal(
                    output.ToArray(),
                    last.Frequency));
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Ошибка онлайн-фильтрации: " + ex.Message);
            }
        }

        #endregion

        #region Анализ выхода за диапазон

        private void AnalyzeRange_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_signals.Count == 0)
            {
                MessageBox.Show("Нет сигналов.");
                return;
            }

            double min;
            double max;
            double minDuration;

            if (!TryParseDouble(
                RangeMinBox,
                out min,
                "Минимальное значение") ||
                !TryParseDouble(
                RangeMaxBox,
                out max,
                "Максимальное значение") ||
                !TryParseDouble(
                MinDurationBox,
                out minDuration,
                "Минимальная длительность"))
            {
                return;
            }

            if (min >= max || minDuration < 0)
            {
                MessageBox.Show(
                    "Проверьте границы и длительность.");
                return;
            }

            try
            {
                SingleChannelSignal last = _signals.Last();

                if (last.Frequency > int.MaxValue)
                {
                    MessageBox.Show(
                        "Частота сигнала слишком велика для анализатора.");
                    return;
                }

                int sampleRate = Math.Max(
                    1,
                    (int)Math.Round(last.Frequency));

                SingleChannelRangeAnalyzer analyzer =
                    new SingleChannelRangeAnalyzer(
                        min,
                        max,
                        minDuration,
                        sampleRate);

                _detectedRanges.Clear();

                analyzer.OutOfRangeDetected += (s, args) =>
                {
                    _detectedRanges.Add(args);
                };

                analyzer.Analyze(
                    last.Data,
                    last.Frequency);

                RedrawPlot();

                MessageBox.Show(
                    "Найдено выходов за диапазон: " +
                    _detectedRanges.Count);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Ошибка анализа диапазона: " + ex.Message);
            }
        }

        #endregion

        #region Сохранение и загрузка разметки

        // Сохранение разметки

        private void SaveMarkup_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_detectedRanges.Count == 0)
            {
                MessageBox.Show("Нет разметки.");
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "CSV файл (*.csv)|*.csv",
                FileName = "Markup",
                DefaultExt = "csv"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    using (StreamWriter writer =
                        new StreamWriter(dialog.FileName))
                    {
                        writer.WriteLine("StartTime;EndTime");

                        foreach (OutOfRangeEventArgs range
                            in _detectedRanges)
                        {
                            writer.WriteLine(
                                range.StartTime.ToString(
                                    CultureInfo.InvariantCulture) + ";" +
                                range.EndTime.ToString(
                                    CultureInfo.InvariantCulture));
                        }
                    }

                    MessageBox.Show("Разметка сохранена.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Ошибка сохранения разметки: " + ex.Message);
                }
            }
        }

        // Загрузка разметки

        private void LoadMarkup_Click(
            object sender,
            RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Filter = "CSV файл (*.csv)|*.csv",
                CheckFileExists = true
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    string[] lines =
                        File.ReadAllLines(dialog.FileName);

                    List<OutOfRangeEventArgs> loadedRanges =
                        new List<OutOfRangeEventArgs>();

                    for (int i = 1; i < lines.Length; i++)
                    {
                        string[] parts = lines[i].Split(';');

                        if (parts.Length != 2)
                        {
                            throw new FormatException(
                                "Некорректная разметка в строке " +
                                (i + 1));
                        }

                        double start = 0;
                        double end = 0;

                        bool valid =
                            double.TryParse(
                                parts[0],
                                NumberStyles.Float,
                                CultureInfo.InvariantCulture,
                                out start) &&
                            double.TryParse(
                                parts[1],
                                NumberStyles.Float,
                                CultureInfo.InvariantCulture,
                                out end) &&
                            !double.IsNaN(start) &&
                            !double.IsInfinity(start) &&
                            !double.IsNaN(end) &&
                            !double.IsInfinity(end) &&
                            start >= 0 &&
                            end > start;

                        if (!valid)
                        {
                            throw new FormatException(
                                "Некорректная разметка в строке " +
                                (i + 1));
                        }

                        loadedRanges.Add(
                            new OutOfRangeEventArgs(
                                0,
                                0,
                                start,
                                end));
                    }

                    _detectedRanges.Clear();
                    _detectedRanges.AddRange(loadedRanges);

                    RedrawPlot();

                    MessageBox.Show("Разметка загружена.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Ошибка загрузки разметки: " + ex.Message);
                }
            }
        }

        #endregion


        private void Resample_Click(object sender, RoutedEventArgs e)
        {
            if (_signals.Count == 0)
            {
                MessageBox.Show("Нет сигналов для изменения частоты.");
                return;
            }

            float newFrequency;

            if (!float.TryParse(
                NewFrequencyBox.Text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out newFrequency) ||
                newFrequency <= 0 ||
                float.IsNaN(newFrequency) ||
                float.IsInfinity(newFrequency))
            {
                MessageBox.Show("Введите корректную положительную частоту.");
                return;
            }

            try
            {
                int lastIndex = _signals.Count - 1;

                SingleChannelSignal resampled =
                    Resampler.Resample(
                        _signals[lastIndex],
                        newFrequency);

                _signals[lastIndex] = resampled;

                _detectedRanges.Clear();
                RedrawPlot();

                MessageBox.Show("Частота успешно изменена.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Ошибка изменения частоты: " + ex.Message);
            }
        }

    }
}
