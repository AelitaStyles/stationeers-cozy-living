// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Common contract implemented by <see cref="DancefloorTile"/> and <see cref="DancefloorConnector"/>
/// for grid-adjacent power propagation across contiguous dance floors.
/// </summary>
internal interface IDancefloorPiece {
	/// <summary>World position of this dancefloor tile.</summary>
	Vector3 WorldPosition { get; }

	/// <summary><c>true</c> while this piece is fully constructed and able to conduct floor power.</summary>
	bool IsFloorBuilt { get; }

	/// <summary><c>true</c> when this piece is an actively powered, switched-on edge power connector.</summary>
	bool IsActivePowerSource { get; }

	/// <summary>Updates whether this piece is currently energised by a connected dancefloor power source.</summary>
	void SetFloorPowered(bool powered);
}

/// <summary>
/// Tracks all placed dancefloor tiles and edge power connectors on the 2 m horizontal grid,
/// propagating power via BFS flood-fill so a single <see cref="DancefloorConnector"/> energises
/// an entire contiguous dance floor without interfering with shuttle <c>LandingPadNetwork</c>s.
/// </summary>
internal static class DancefloorPowerGrid {
	private readonly struct CellKey : System.IEquatable<CellKey> {
		public readonly int X;
		public readonly int Y;
		public readonly int Z;

		public CellKey(int x, int y, int z) {
			X = x;
			Y = y;
			Z = z;
		}

		public bool Equals(CellKey other) => X == other.X && Y == other.Y && Z == other.Z;
		public override bool Equals(object obj) => obj is CellKey other && Equals(other);
		public override int GetHashCode() => unchecked(((X * 73856093) ^ (Y * 19349663)) ^ (Z * 83492791));
	}

	private static readonly CellKey[] CardinalOffsets = {
		new(1, 0, 0),
		new(-1, 0, 0),
		new(0, 0, 1),
		new(0, 0, -1)
	};

	private static readonly Dictionary<IDancefloorPiece, CellKey> PieceToCell = new();
	private static readonly Dictionary<CellKey, List<IDancefloorPiece>> CellToPieces = new();
	private static volatile bool _dirty;

	/// <summary>Registers a placed dancefloor piece and schedules a power propagation pass.</summary>
	public static void Register(IDancefloorPiece piece) {
		if (piece == null) {
			return;
		}
		Unregister(piece);
		CellKey key = ToCellKey(piece.WorldPosition);
		PieceToCell[piece] = key;
		if (!CellToPieces.TryGetValue(key, out List<IDancefloorPiece> bucket)) {
			bucket = new List<IDancefloorPiece>(2);
			CellToPieces[key] = bucket;
		}
		bucket.Add(piece);
		_dirty = true;
	}

	/// <summary>Unregisters a destroyed dancefloor piece and schedules a power propagation pass.</summary>
	public static void Unregister(IDancefloorPiece piece) {
		if (piece == null || !PieceToCell.TryGetValue(piece, out CellKey key)) {
			return;
		}
		PieceToCell.Remove(piece);
		if (CellToPieces.TryGetValue(key, out List<IDancefloorPiece> bucket)) {
			bucket.Remove(piece);
			if (bucket.Count == 0) {
				CellToPieces.Remove(key);
			}
		}
		_dirty = true;
	}

	/// <summary>Marks the dancefloor grid dirty after a connector toggles power/switch or finishes building.</summary>
	public static void MarkDirty() => _dirty = true;

	/// <summary>Flushes any pending BFS power propagation pass (called from <see cref="CozyLivingPlugin.Update"/>).</summary>
	public static void FlushIfDirty() {
		if (!_dirty) {
			return;
		}
		_dirty = false;
		RecomputePower();
	}

	/// <summary>Clears all tracked dancefloor pieces on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() {
		PieceToCell.Clear();
		CellToPieces.Clear();
		_dirty = false;
	}

	private static void RecomputePower() {
		if (PieceToCell.Count == 0) {
			return;
		}

		HashSet<IDancefloorPiece> powered = new();
		Queue<CellKey> frontier = new();
		HashSet<CellKey> visitedCells = new();

		SeedFrontier(frontier, visitedCells);
		while (frontier.Count > 0) {
			ExpandCell(frontier.Dequeue(), powered, visitedCells, frontier);
		}

		foreach (IDancefloorPiece piece in PieceToCell.Keys) {
			piece.SetFloorPowered(powered.Contains(piece));
		}
	}

	private static void SeedFrontier(Queue<CellKey> frontier, HashSet<CellKey> visitedCells) {
		foreach (KeyValuePair<IDancefloorPiece, CellKey> kvp in PieceToCell) {
			if (kvp.Key.IsFloorBuilt && kvp.Key.IsActivePowerSource && visitedCells.Add(kvp.Value)) {
				frontier.Enqueue(kvp.Value);
			}
		}
	}

	private static void ExpandCell(
		CellKey current,
		HashSet<IDancefloorPiece> powered,
		HashSet<CellKey> visitedCells,
		Queue<CellKey> frontier
	) {
		if (!CellToPieces.TryGetValue(current, out List<IDancefloorPiece> bucket)) {
			return;
		}
		bool conducted = false;
		for (int i = 0; i < bucket.Count; i++) {
			if (bucket[i].IsFloorBuilt) {
				powered.Add(bucket[i]);
				conducted = true;
			}
		}
		if (conducted) {
			EnqueueNeighbours(current, visitedCells, frontier);
		}
	}

	private static void EnqueueNeighbours(CellKey current, HashSet<CellKey> visited, Queue<CellKey> frontier) {
		for (int i = 0; i < CardinalOffsets.Length; i++) {
			CellKey next = new(current.X + CardinalOffsets[i].X, current.Y, current.Z + CardinalOffsets[i].Z);
			if (CellToPieces.ContainsKey(next) && visited.Add(next)) {
				frontier.Enqueue(next);
			}
		}
	}

	// Floor(pos * 0.5 + 0.25) avoids IEEE banker's rounding discontinuities at Stationeers' odd-integer 2 m grid centres (1, 3, 5...).
	private static CellKey ToCellKey(Vector3 pos) => new(
		Mathf.FloorToInt(pos.x * 0.5f + 0.25f),
		Mathf.FloorToInt(pos.y * 0.5f + 0.25f),
		Mathf.FloorToInt(pos.z * 0.5f + 0.25f)
	);
}
