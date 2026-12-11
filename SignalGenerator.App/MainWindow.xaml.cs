using Microsoft.Win32;
using SignalProcessing.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SignalGenerator.App.Rendering;

namespace SignalGenerator.App
{
    public enum SignalType
    {
        Sine,
        Line,
        Noise
    }

    public partial class MainWindow : Window
    {
        private readonly List<SingleChannelSignal> _signals =
            new List<SingleChannelSignal>();

        private readonly List<OutOfRangeEventArgs> _detectedRanges =
            new List<OutOfRangeEventArgs>();

        private readonly ThresholdAnalyzer _analyzer =
            new ThresholdAnalyzer();

        private SignalMarkerRenderer _markerRenderer;

        private SignalAnalysisResult _analysisResult;

        public MainWindow()
        {
            InitializeComponent();

            _markerRenderer = new SignalMarkerRenderer(WpfPlot1.Plot);

            _analyzer.MarkerDetected += ShowMarker;
            _analyzer.MarkerDetected += AppendMarkerRow;

            SignalTypeComboBox.ItemsSource = Enum.GetValues(typeof(SignalType));
            SignalTypeComboBox.SelectedIndex = 0;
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

        #region Анализ пересечений порога

        private void FindCrossings_Click(object sender, RoutedEventArgs e)
        {
            if (_signals.Count == 0)
            {
                MessageBox.Show("Сначала создайте или загрузите сигнал.");
                return;
            }

            float threshold;

            if (!TryParseFloat(
                ThresholdTextBox,
                out threshold,
                "Введите корректное значение порога"))
            {
                return;
            }

            try
            {
                ClearAnalysis();

                SingleChannelSignal signal = _signals.Last();

                _analysisResult = _analyzer.Analyze(signal, threshold);

                WpfPlot1.Refresh();
            }
            catch (Exception ex)
            {
                ClearAnalysis();
                MessageBox.Show(
                    "Ошибка анализа пересечений: " + ex.Message,
                    "Ошибка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void ClearMarkers_Click(object sender, RoutedEventArgs e)
        {
            _markerRenderer.ClearMarkers();

            MarkerListBox.Items.Clear();
            SummaryTextBlock.Text = "Найдено пересечений: 0";
            _analysisResult = null;

            WpfPlot1.Refresh();
        }

        #endregion

        private void ClearAnalysis()
        {
            if (_markerRenderer != null)
                _markerRenderer.ClearMarkers();

            if (MarkerListBox != null)
                MarkerListBox.Items.Clear();

            if (SummaryTextBlock != null)
                SummaryTextBlock.Text = "Найдено пересечений: 0";

            _analysisResult = null;
        }

        #region Обработчики обнаружения маркеров

        private void ShowMarker(object sender, MarkerDetectedEventArgs e)
        {
            _markerRenderer.AddMarker(
                e.Time,
                e.Value,
                e.Marker.Direction);
        }

        private void AppendMarkerRow(object sender, MarkerDetectedEventArgs e)
        {
            string direction = e.Marker.Direction == CrossingDirection.Up
                ? "Вверх"
                : "Вниз";

            MarkerListBox.Items.Add(
                "Индекс: " + e.Marker.SampleIndex +
                " | Время: " + e.Time.ToString("F3", CultureInfo.InvariantCulture) +
                " с | Значение: " + e.Value.ToString("F3", CultureInfo.InvariantCulture) +
                " | " + direction);

            SummaryTextBlock.Text =
                "Найдено пересечений: " + MarkerListBox.Items.Count;
        }

        #endregion

        #region Работа с сигналами и графиком

        private void AddSignal(SingleChannelSignal signal)
        {
            ClearAnalysis();

            _signals.Add(signal);
            _detectedRanges.Clear();

            RedrawPlot();
        }


        private void RedrawPlot()
        {
            if (_markerRenderer != null)
                _markerRenderer.ClearMarkers();

            WpfPlot1.Plot.Clear();

            // Добавляем сигналы на график.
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

            // Добавляем разметку выхода за диапазон.
            foreach (OutOfRangeEventArgs range in _detectedRanges)
            {
                WpfPlot1.Plot.AddRectangle(
                    range.StartTime,
                    range.EndTime,
                    yMin,
                    yMax);
            }

            // Восстанавливаем маркеры после перерисовки графика.
            if (_analysisResult != null && _markerRenderer != null)
            {
                foreach (SignalMarker marker in _analysisResult.Markers)
                {
                    MarkerDetectedEventArgs args =
                        new MarkerDetectedEventArgs(_analysisResult.Signal, marker);

                    _markerRenderer.AddMarker(
                        args.Time,
                        args.Value,
                        marker.Direction);
                }
            }

            WpfPlot1.Plot.AxisAuto();
            WpfPlot1.Refresh();
        }



        #endregion

        #region Генерация сигналов

        private bool TryParseFloat(TextBox box, out float value, string message)
        {
            if (float.TryParse(
                    box.Text,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out value) &&
                !float.IsNaN(value) &&
                !float.IsInfinity(value))
            {
                return true;
            }

            MessageBox.Show(message, "Ошибка ввода");
            return false;
        }

        private bool TryGetSamplingParameters(out SamplingParameters sampling)
        {
            sampling = null;
            float duration;
            float samplingRate;

            if (!TryParseFloat(LengthBox, out duration, "Некорректная длительность") ||
                !TryParseFloat(SampleRateBox, out samplingRate, "Некорректная частота"))
            {
                return false;
            }

            try
            {
                sampling = new SamplingParameters(samplingRate, duration);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                MessageBox.Show("Частота и длительность должны быть положительными.", "Ошибка ввода");
                return false;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось создать параметры дискретизации: " + ex.Message);
                return false;
            }
        }

        private GeneratorParameters ReadParameters(SignalType type)
        {
            float first;
            float second;
            float third;

            switch (type)
            {
                case SignalType.Sine:
                    if (!TryParseFloat(PeriodBox, out first, "Некорректный период") ||
                        !TryParseFloat(PhaseBox, out second, "Некорректная фаза") ||
                        !TryParseFloat(AmplitudeBox, out third, "Некорректная амплитуда"))
                        return null;

                    return new SineParameters
                    {
                        Period = first,
                        Phase = second,
                        Amplitude = third
                    };

                case SignalType.Line:
                    if (!TryParseFloat(KBox, out first, "Некорректный коэффициент k") ||
                        !TryParseFloat(BBox, out second, "Некорректный свободный член b"))
                        return null;

                    return new LineParameters { K = first, B = second };

                case SignalType.Noise:
                    if (!TryParseFloat(NoiseRangeBox, out first, "Некорректный размах шума"))
                        return null;

                    return new NoiseParameters { Range = first };

                default:
                    MessageBox.Show("Неизвестный тип сигнала.");
                    return null;
            }
        }

        private void SignalTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SinePanel == null || LinePanel == null || NoisePanel == null ||
                SignalTypeComboBox.SelectedItem == null)
                return;

            SinePanel.Visibility = Visibility.Collapsed;
            LinePanel.Visibility = Visibility.Collapsed;
            NoisePanel.Visibility = Visibility.Collapsed;

            switch ((SignalType)SignalTypeComboBox.SelectedItem)
            {
                case SignalType.Sine:
                    SinePanel.Visibility = Visibility.Visible;
                    break;
                case SignalType.Line:
                    LinePanel.Visibility = Visibility.Visible;
                    break;
                case SignalType.Noise:
                    NoisePanel.Visibility = Visibility.Visible;
                    break;
            }
        }

        private void Generate_Click(object sender, RoutedEventArgs e)
        {
            if (SignalTypeComboBox.SelectedItem == null)
            {
                MessageBox.Show("Выберите тип сигнала.");
                return;
            }

            SamplingParameters sampling;
            if (!TryGetSamplingParameters(out sampling))
                return;

            SignalType selectedType = (SignalType)SignalTypeComboBox.SelectedItem;
            GeneratorParameters parameters = ReadParameters(selectedType);
            if (parameters == null)
                return;

            try
            {
                ISignalGenerator generator = SignalGeneratorFactory.Create(parameters);
                SingleChannelSignal signal = generator.Generate(sampling);
                AddSignal(signal);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка генерации сигнала: " + ex.Message,
                    "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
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
            ClearAnalysis();

            _signals.RemoveAt(_signals.Count - 1);
            _detectedRanges.Clear();

            RedrawPlot();
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            ClearAnalysis();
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
            ClearAnalysis();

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
