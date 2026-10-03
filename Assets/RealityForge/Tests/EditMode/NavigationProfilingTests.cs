using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using RealityForge.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Debug = UnityEngine.Debug;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// S3-T06 profiling evidence. Compares the two candidate methods on the same scene: Unity's runtime NavMesh (update
    /// after one obstacle moves) and the tabletop grid (restamp one obstacle, then search). Prints the numbers. The only
    /// assertion is that the grid, which the field uses, stays inside the frame budget.
    /// </summary>
    public class NavigationProfilingTests
    {
        const int Obstacles = 12;
        const int Rounds = 20;

        static Vector3 ObstaclePosition(int i) => new Vector3(-1.5f + i * 0.27f, 0.05f, (i % 2 == 0 ? 1 : -1) * 0.4f);

        [Test]
        public void CompareNavMeshUpdateWithGridRestamp()
        {
            // ---- NavMesh: a 4 m desk and twelve 20 x 120 cm boxes, one of them moving. ----
            var sources = new List<NavMeshBuildSource>();
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                size = new Vector3(4f, 0.02f, 4f),
                transform = Matrix4x4.Translate(new Vector3(0f, -0.01f, 0f)),
                area = 0,
            });
            for (var i = 0; i < Obstacles; i++)
            {
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    size = new Vector3(0.2f, 0.1f, 1.2f),
                    transform = Matrix4x4.TRS(ObstaclePosition(i), Quaternion.Euler(0f, i * 15f, 0f), Vector3.one),
                    area = 1,
                });
            }

            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.03f;
            settings.agentHeight = 0.1f;
            settings.agentClimb = 0.01f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.01f;
            var bounds = new Bounds(Vector3.zero, new Vector3(4.2f, 0.5f, 4.2f));

            var buildWatch = Stopwatch.StartNew();
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            buildWatch.Stop();
            var instance = NavMesh.AddNavMeshData(data);

            var moving = sources[1];
            var updateWatch = new Stopwatch();
            for (var r = 0; r < Rounds; r++)
            {
                moving.transform = Matrix4x4.Translate(ObstaclePosition(0) + new Vector3(Mathf.Sin(r * 0.5f) * 0.3f, 0f, 0f));
                sources[1] = moving;
                updateWatch.Start();
                NavMeshBuilder.UpdateNavMeshData(data, settings, sources, bounds);
                updateWatch.Stop();
            }

            var navPath = new NavMeshPath();
            var navSearch = Stopwatch.StartNew();
            for (var r = 0; r < Rounds; r++) NavMesh.CalculatePath(new Vector3(-1.9f, 0f, -1.9f), new Vector3(1.9f, 0f, 1.9f), NavMesh.AllAreas, navPath);
            navSearch.Stop();
            NavMesh.RemoveNavMeshData(instance);

            // ---- Grid: same desk and obstacles at 2.5 cm. ----
            var grid = new NavGrid(new Vector2(4f, 4f), 0.025f);
            var finder = new GridPathfinder(grid);
            var footprints = new Footprint[Obstacles];
            for (var i = 0; i < Obstacles; i++)
            {
                var p = ObstaclePosition(i);
                footprints[i] = new Footprint(new Vector2(p.x, p.z), new Vector2(0.13f, 0.63f), -i * 15f * Mathf.Deg2Rad);
                grid.Add(footprints[i]);
            }

            var path = new List<Vector2>(128);
            finder.Find(new Vector2(-1.9f, -1.9f), new Vector2(1.9f, 1.9f), path);
            var restampWatch = new Stopwatch();
            var searchWatch = new Stopwatch();
            for (var r = 0; r < Rounds * 10; r++)
            {
                restampWatch.Start();
                grid.Remove(footprints[0]);
                var p = ObstaclePosition(0);
                footprints[0].Center = new Vector2(p.x + Mathf.Sin(r * 0.5f) * 0.3f, p.z);
                grid.Add(footprints[0]);
                restampWatch.Stop();
                searchWatch.Start();
                finder.Find(new Vector2(-1.9f, -1.9f), new Vector2(1.9f, 1.9f), path);
                searchWatch.Stop();
            }

            var navBuildMs = buildWatch.Elapsed.TotalMilliseconds;
            var navUpdateMs = updateWatch.Elapsed.TotalMilliseconds / Rounds;
            var navSearchMs = navSearch.Elapsed.TotalMilliseconds / Rounds;
            var gridRestampMs = restampWatch.Elapsed.TotalMilliseconds / (Rounds * 10);
            var gridSearchMs = searchWatch.Elapsed.TotalMilliseconds / (Rounds * 10);
            var line = $"[NavProfile] navmesh_build_ms={navBuildMs:F2} navmesh_update_ms={navUpdateMs:F2} navmesh_search_ms={navSearchMs:F3} " +
                       $"grid_restamp_ms={gridRestampMs:F4} grid_search_ms={gridSearchMs:F3} grid_cells={grid.CellCount} navmesh_path={navPath.status}";
            Debug.Log(line);
            TestContext.WriteLine(line);

            Assert.Less(gridRestampMs + gridSearchMs, 4.0, "The grid method must fit a frame on the editor machine.");
        }
    }
}
