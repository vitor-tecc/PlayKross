import { useCallback, useEffect, useRef, useState } from "react";
import type { RoomSnapshot } from "../api/contracts";

export type ActivityKind = "joined" | "left" | "started" | "stopped";
export interface Activity { id: number; kind: ActivityKind; nickname: string }

export const ACTIVITY_VISIBLE_MS = 5000;
const maximumVisible = 4;

/** Compares two snapshots of the same room and lists what other people did. */
export function roomChanges(previous: RoomSnapshot, current: RoomSnapshot, selfId: string): Omit<Activity, "id">[] {
  const changes: Omit<Activity, "id">[] = [];
  const before = new Map(previous.participants.map(participant => [participant.sessionId, participant.nickname]));
  const after = new Map(current.participants.map(participant => [participant.sessionId, participant.nickname]));
  for (const [id, nickname] of after) if (id !== selfId && !before.has(id)) changes.push({ kind: "joined", nickname });
  for (const [id, nickname] of before) if (id !== selfId && !after.has(id)) changes.push({ kind: "left", nickname });
  const streamsBefore = new Map(previous.streams.map(stream => [stream.streamId, stream]));
  const streamsAfter = new Map(current.streams.map(stream => [stream.streamId, stream]));
  for (const [id, stream] of streamsAfter) if (stream.ownerSessionId !== selfId && !streamsBefore.has(id)) changes.push({ kind: "started", nickname: stream.nickname });
  for (const [id, stream] of streamsBefore) if (stream.ownerSessionId !== selfId && !streamsAfter.has(id)) changes.push({ kind: "stopped", nickname: stream.nickname });
  return changes;
}

/** Short-lived notifications about people and broadcasts arriving or leaving. */
export function useRoomActivity(room: RoomSnapshot | null, selfId: string | null): { activities: Activity[]; dismiss: (id: number) => void } {
  const [activities, setActivities] = useState<Activity[]>([]);
  const previous = useRef<RoomSnapshot | null>(null);
  const nextId = useRef(1);
  const timers = useRef(new Map<number, ReturnType<typeof setTimeout>>());

  const dismiss = useCallback((id: number) => {
    const timer = timers.current.get(id);
    if (timer) clearTimeout(timer);
    timers.current.delete(id);
    setActivities(current => current.filter(activity => activity.id !== id));
  }, []);

  useEffect(() => {
    const before = previous.current;
    previous.current = room;
    if (!room || !selfId) { setActivities([]); return; }
    // The first snapshot of a room is its starting state, not news.
    if (!before || before.roomId !== room.roomId || before.revision >= room.revision) return;
    const added = roomChanges(before, room, selfId).map(change => ({ ...change, id: nextId.current++ }));
    if (added.length === 0) return;
    for (const activity of added) timers.current.set(activity.id, setTimeout(() => dismiss(activity.id), ACTIVITY_VISIBLE_MS));
    setActivities(current => [...current, ...added].slice(-maximumVisible));
  }, [room, selfId, dismiss]);

  useEffect(() => () => { timers.current.forEach(timer => clearTimeout(timer)); timers.current.clear(); }, []);
  return { activities, dismiss };
}
