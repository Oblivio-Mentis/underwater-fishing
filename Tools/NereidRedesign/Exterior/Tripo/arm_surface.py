"""Fit the authored suckers and nerve folds to the final arm surface in bow metres."""
import numpy as np
from mathutils.bvhtree import BVHTree


def unit(v):
    return v / np.linalg.norm(v)


def section_frame(rings, centers, i):
    tangent = unit(centers[min(i + 1, 42)] - centers[max(0, i - 1)])
    radial = rings[i, 0] - centers[i]
    radial = unit(radial - tangent * radial.dot(tangent))
    return np.column_stack((radial, np.cross(tangent, radial), tangent))


def fit(neutral, fitted, parts):
    skin, folds, cups = ("Nereid_Creature" + name for name in ("Skin", "Dark", "Gill"))
    arms = [ids for ids in parts[skin] if len(ids) == 43 * 18]
    nerves = [ids for ids in parts[folds] if len(ids) == 43 * 7]
    suckers = [ids for ids in parts[cups] if len(ids) == 7 * 10]
    if (len(arms), len(nerves), len(suckers)) != (8, 16, 144):
        raise ValueError("Unexpected topology of the eight bow arms")
    tags = {name: np.zeros((len(fitted[name]), 2)) for name in (skin, folds, cups)}
    quads = [(i*18+j, i*18+(j+1)%18, (i+1)*18+(j+1)%18, (i+1)*18+j)
             for i in range(42) for j in range(18)]
    for arm, ids in enumerate(arms):
        rest = neutral[skin][ids].reshape(43, 18, 3)
        rings = fitted[skin][ids].reshape(43, 18, 3)
        old, new = rest.mean(axis=1), rings.mean(axis=1)
        # Mesh components follow the arm and ring order in build_creature.py.
        index = 1 + arm % 4
        tags[skin][ids] = np.column_stack((np.full(len(ids), index), np.repeat(np.arange(43)/42, 18)))
        tree = BVHTree.FromPolygons(rings.reshape(-1, 3).tolist(), quads)

        def surface(origin, direction):
            point, normal, _, _ = tree.ray_cast(origin, direction)
            if point is None:
                raise ValueError(f"Missed surface of arm {arm}, ring {i}")
            return np.asarray(point), np.asarray(normal)

        for i in range(43):
            frame = section_frame(rings, new, i)
            rotation = frame @ section_frame(rest, old, i).T
            scale = np.linalg.norm(rings[i]-new[i]) / np.linalg.norm(rest[i]-old[i])
            # Use the actual faceted cross-section, including the curled tips.
            def radial_contact(center):
                offset = rotation @ (center-old[i])
                direction = unit(offset-frame[:, 2]*offset.dot(frame[:, 2]))
                # Intersect the actual ring edges, including at the open end caps.
                distances = (rings[i]-new[i]) @ np.cross(frame[:, 2], direction)
                for j, left in enumerate(distances):
                    k = (j+1) % 18
                    right = distances[k]
                    if left*right > 0 or left == right:
                        continue
                    point = rings[i,j] + (rings[i,k]-rings[i,j]) * (left/(left-right))
                    if (point-new[i]).dot(direction) > 0:
                        normal = np.asarray(tree.find_nearest(point)[1])
                        return point, normal if normal.dot(direction) > 0 else -normal
                raise ValueError(f"No radial edge on arm {arm}, ring {i}")

            for fold in nerves[arm*2:arm*2+2]:
                row = fold[i*7:i*7+7]
                points = neutral[folds][row]
                center = points.mean(axis=0)
                seat, _ = radial_contact(center)
                fitted[folds][row] = seat + (points-center) @ rotation.T * scale
                tags[folds][row] = (index, i/42)

            if i not in range(5, 38, 4):
                continue
            start = arm*18 + (i-5)//4*2
            for cup in suckers[start:start+2]:
                points = neutral[cups][cup].reshape(7, 10, 3)
                centers = points.mean(axis=1)
                old_normal = unit(centers[3]-centers[0])
                x_axis = unit(points[2, 0]-centers[2])
                local = points.reshape(-1, 3)-centers[2]
                seat, normal = radial_contact(centers[2])
                across = unit(np.cross(frame[:, 2], normal))
                along = np.cross(normal, across)
                radius = np.linalg.norm(points[2, 0]-centers[2])*scale
                lateral = local @ x_axis * scale
                axial = local @ np.cross(old_normal, x_axis) * scale
                # Each concentric ring follows the hide under it. The skirt penetrates
                # the skin and the rolled lip stands proud even on a tight bend.
                heights = np.repeat([-.09, .035, .17, .24, .12, .035, .025], 10)
                for k, vertex in enumerate(cup):
                    plane = seat + across*lateral[k] + along*axial[k]
                    contact, _ = surface(plane + normal*radius*2, -normal)
                    fitted[cups][vertex] = contact + normal*radius*heights[k]
                stride = np.linalg.norm(new[i+1]-new[i-1])*.5
                tags[cups][cup, 0] = index
                tags[cups][cup, 1] = (i + axial / stride) / 42
    return tags
