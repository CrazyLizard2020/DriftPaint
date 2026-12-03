using System;
using System.Collections.Generic;
using DriftPaint.Paint;
using DriftPaint.Teams;
using NUnit.Framework;
using UnityEngine;

namespace DriftPaint.Tests
{
    public class PaintGridLayoutTests
    {
        [Test]
        public void Default_Is128CenteredOnOrigin()
        {
            PaintGridLayout layout = PaintGridLayout.Default;
            Assert.AreEqual(128, layout.Width);
            Assert.AreEqual(128, layout.Height);
            Assert.AreEqual(new Vector2(-64f, -64f), layout.Origin);
        }

        [Test]
        public void Rectangle_IndexesRowsByWidth()
        {
            var layout = PaintGridLayout.Centered(300, 200, new Vector2(10f, -5f));

            Assert.IsTrue(layout.TryGetIndex(new Vector3(-140f, 0f, -105f), out int first));
            Assert.AreEqual(0, first);
            Assert.IsTrue(layout.TryGetIndex(new Vector3(159.5f, 0f, 94.5f), out int last));
            Assert.AreEqual(layout.CellCount - 1, last);
            Assert.IsTrue(layout.TryGetIndex(new Vector3(-139.5f, 0f, -104.5f + 1f), out int secondRow));
            Assert.AreEqual(300, secondRow);
            Assert.IsFalse(layout.TryGetIndex(new Vector3(160f, 0f, 0f), out _));
            Assert.AreEqual(new Vector2(-139.5f, -104.5f), layout.CellCenter(0));
        }

        [Test]
        public void MoreThanMaxCells_IsRejected()
        {
            Assert.IsTrue(PaintGridLayout.IsValidSize(256, 256));
            Assert.IsTrue(PaintGridLayout.IsValidSize(512, 128));
            Assert.IsFalse(PaintGridLayout.IsValidSize(257, 256));
            Assert.IsFalse(PaintGridLayout.IsValidSize(0, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PaintGridLayout(300, 300, Vector2.zero));
        }

        [Test]
        public void Clamp_ShrinksTheSideThatChanged()
        {
            var size = new Vector2Int(400, 256);
            Assert.IsTrue(PaintSystem.ClampGridSize(ref size, new Vector2Int(256, 256)));
            Assert.AreEqual(new Vector2Int(256, 256), size);

            size = new Vector2Int(128, 1000);
            Assert.IsTrue(PaintSystem.ClampGridSize(ref size, new Vector2Int(128, 128)));
            Assert.AreEqual(new Vector2Int(128, 512), size);

            size = new Vector2Int(200, 200);
            Assert.IsFalse(PaintSystem.ClampGridSize(ref size, new Vector2Int(128, 128)));
        }

        [Test]
        public void Rasterizer_ClipsAtTheLayoutEdge()
        {
            var layout = PaintGridLayout.Centered(20, 10, Vector2.zero);
            var cells = new List<int>();
            PaintRasterizer.Rasterize(layout, new Vector3(5.5f, 0f, 0.5f), new Vector3(40f, 0f, 0.5f), PaintRules.SmallWidth, cells);
            Assert.AreEqual(5, cells.Count);
            foreach (int cell in cells) Assert.That(cell, Is.InRange(0, layout.CellCount - 1));
        }

        [Test]
        public void Snapshot_RoundTripKeepsSize()
        {
            var layout = PaintGridLayout.Centered(256, 256, Vector2.zero);
            var snapshot = new PaintSnapshot(layout);
            var random = new System.Random(3);
            for (int i = 0; i < snapshot.CellCount; i++)
            {
                snapshot.Teams[i] = (byte)random.Next(3);
                snapshot.Owners[i] = random.Next(1, 5);
            }

            PaintSnapshot decoded = PaintCodec.DecodeSnapshot(PaintCodec.EncodeSnapshot(snapshot));

            Assert.AreEqual(256, decoded.Width);
            Assert.AreEqual(256, decoded.Height);
            CollectionAssert.AreEqual(snapshot.Teams, decoded.Teams);
            CollectionAssert.AreEqual(snapshot.Owners, decoded.Owners);
        }

        [Test]
        public void Grid_UsesItsLayout()
        {
            var grid = new PaintGrid(PaintGridLayout.Centered(7, 3, Vector2.zero));
            Assert.AreEqual(21, grid.CellCount);
            Assert.IsTrue(grid.Paint(20, TeamId.A, 1));
            Assert.IsFalse(grid.Paint(21, TeamId.A, 1));
            Assert.AreEqual(TeamId.A, grid.GetTeamAt(new Vector3(3.2f, 0f, 1.2f)));
        }
    }
}
