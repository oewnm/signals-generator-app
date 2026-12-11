using System;
using System.Collections.Generic;
using System.Drawing;
using ScottPlot;
using ScottPlot.Plottable;
using SignalProcessing.Core;

namespace SignalGenerator.App.Rendering
{
    /// <summary>
    /// Отвечает за отображение маркеров пересечений на графике.
    /// </summary>
    public sealed class SignalMarkerRenderer
    {
        private readonly Plot _plot;
        private readonly List<MarkerPlot> _markers =
            new List<MarkerPlot>();

        /// <summary>
        /// Создаёт средство отображения маркеров.
        /// </summary>
        /// <param name="plot">График ScottPlot.</param>
        /// <exception cref="ArgumentNullException">
        /// Если график равен null.
        /// </exception>
        public SignalMarkerRenderer(Plot plot)
        {
            if (plot == null)
                throw new ArgumentNullException(nameof(plot));

            _plot = plot;
        }

        /// <summary>
        /// Добавляет маркер пересечения на график.
        /// </summary>
        /// <param name="time">Время пересечения в секундах.</param>
        /// <param name="value">Значение сигнала.</param>
        /// <param name="direction">Направление пересечения.</param>
        public void AddMarker(
            float time,
            float value,
            CrossingDirection direction)
        {
            Color color;

            switch (direction)
            {
                case CrossingDirection.Up:
                    color = Color.Green;
                    break;

                case CrossingDirection.Down:
                    color = Color.Red;
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(direction));
            }

            MarkerPlot marker = _plot.AddPoint(
                time,
                value,
                color: color,
                size: 9,
                shape: MarkerShape.filledCircle);

            _markers.Add(marker);
        }

        /// <summary>
        /// Удаляет только маркеры, созданные этим объектом.
        /// </summary>
        public void ClearMarkers()
        {
            foreach (MarkerPlot marker in _markers)
            {
                _plot.Remove(marker);
            }

            _markers.Clear();
        }
    }
}
