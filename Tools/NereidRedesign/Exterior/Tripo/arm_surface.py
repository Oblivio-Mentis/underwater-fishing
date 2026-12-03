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

        for i in range(43):
            frame = section_frame(rings, new, i)
            scale = np.linalg.norm(rings[i]-new[i]) / np.linalg.norm(rest[i]-old[i])
            # Use the actual faceted cross-section, including the curled tips.
            def radial_contact(direction):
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

            side = np.sign(new[0, 0])
            roll = min(1., max(0., (-new[i,1]-6.)/13.))
            ventral = np.array([side*.78, -.80+1.54*roll, .27])
            tangent = frame[:, 2]
            front = unit(ventral-tangent*ventral.dot(tangent))
            cross = np.cross(tangent, front)
            for lane, fold in enumerate(nerves[arm*2:arm*2+2]):
                row = fold[i*7:i*7+7]
                direction = unit(-.14*front + (1 if lane else -1)*cross)
                seat, normal = radial_contact(direction)
                gauge = np.linalg.norm(rings[i]-new[i],axis=1).mean()*.073
                angles = np.arange(7)*(2*np.pi/7)
                transverse = unit(np.cross(tangent,normal))
                fitted[folds][row] = (seat + normal*gauge*(np.cos(angles)[:,None]*.70-.26)
                                      + transverse*gauge*np.sin(angles)[:,None])
                tags[folds][row] = (index, i/42)

            if i not in range(5, 38, 4):
                continue
            start = arm*18 + (i-5)//4*2
            # The oral surface rolls from the underside onto the outside of
            # each planted arm, so the two rows continue to breathe above sand.
            for row, cup in enumerate(suckers[start:start+2]):
                points = neutral[cups][cup].reshape(7, 10, 3)
                centers = points.mean(axis=1)
                old_normal = unit(centers[3]-centers[0])
                x_axis = unit(points[2, 0]-centers[2])
                local = points.reshape(-1, 3)-centers[2]
                direction = unit(front + cross*((row-.5)*1.48))
                seat, normal = radial_contact(direction)
                across = unit(np.cross(frame[:, 2], normal))
                along = np.cross(normal, across)
                radius = np.linalg.norm(points[2, 0]-centers[2])*scale*1.14
                lateral = local @ x_axis * scale*1.14
                axial = local @ np.cross(old_normal, x_axis) * scale*1.20
                # Each concentric ring follows the hide under it. The skirt penetrates
                # the skin and the rolled lip stands proud even on a tight bend.
                heights = np.repeat([-.09, .035, .17, .24, .12, .035, .025], 10)
                for k, vertex in enumerate(cup):
                    plane = seat + across*lateral[k] + along*axial[k]
                    contact, _, _, _ = tree.ray_cast(plane + normal*radius*2, -normal, radius*4)
                    if contact is None:
                        # The lip of an oblique cup can wrap around the tangent
                        # horizon of a curling tip. Seat that vertex on the flank.
                        contact = tree.find_nearest(plane)[0]
                    fitted[cups][vertex] = np.asarray(contact) + normal*radius*heights[k]
                stride = np.linalg.norm(new[i+1]-new[i-1])*.5
                tags[cups][cup, 0] = index
                tags[cups][cup, 1] = (i + axial / stride) / 42
    return tags
