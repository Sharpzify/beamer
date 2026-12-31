using System.Collections.Generic;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>The way to the current target along the roads: a line on the map and the arrows on the road.</summary>
    public sealed partial class GameDirector
    {
        private readonly List<Vector3> route = new List<Vector3>();
        private float routeTimer;

        /// <summary>Points along the roads, starting at the car. In a race it goes on past the next checkpoint.</summary>
        public IReadOnlyList<Vector3> RoutePoints => route;
        /// <summary>How many of the points belong to the way to the current target.</summary>
        public int RouteToTarget { get; private set; }

        /// <summary>Works the way out right now, also while the game is paused, for the open map.</summary>
        private void RefreshRoute()
        {
            routeTimer = 0f;
            UpdateRoute(0f);
        }

        private void UpdateRoute(float dt)
        {
            if (!HasTarget) { if (route.Count > 0) route.Clear(); routeTimer = 0f; return; }
            routeTimer -= dt;
            if (routeTimer <= 0f)
            {
                routeTimer = Guided ? 0.6f : 0.25f; // a trip across the world is a lot longer to search
                route.Clear();
                RoadGraph.Path(car.Place, Target, route);
                RouteToTarget = route.Count;
                if (Current == Activity.Race)
                    for (int i = checkpoint + 1; i < Route.Length; i++) route.Add(CityBuilder.Node(Route[i].x, Route[i].y));
            }
            route[0] = new Vector3(car.Place.x, 0f, car.Place.z);
        }
    }
}
