import { afterEach, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { PlaybackGrant, RoomSnapshot } from "../src/api/contracts";
import type { ViewerDiagnostics } from "../src/media/playerDiagnostics";
import { RoomPage } from "../src/room/RoomPage";
import { signalLevel, StreamPlayer } from "../src/room/StreamPlayer";
import { formatElapsed, nicknameHue } from "../src/room/identity";
import { ACTIVITY_VISIBLE_MS, roomChanges } from "../src/room/useRoomActivity";

const api = vi.hoisted(() => ({ me: vi.fn(), join: vi.fn(), rename: vi.fn(), leave: vi.fn(), playback: vi.fn(), reservePublication: vi.fn(), renewPublication: vi.fn(), stopPublication: vi.fn(), watchRoom: vi.fn(async (_changed: (room: RoomSnapshot) => void, _signal: AbortSignal) => async () => {}) }));
vi.mock("../src/api/roomApi", () => ({ roomApi: api, RoomApiError: class extends Error { status = 401; } }));
afterEach(() => { cleanup(); vi.useRealTimers(); delete window.playkrossPlaybackAudioBlocked; sessionStorage.clear(); history.replaceState(null, "", "/"); vi.clearAllMocks(); vi.restoreAllMocks(); });

const room: RoomSnapshot = { roomId: "room", revision: 1, participants: [{ sessionId: "me", nickname: "Me" }, { sessionId: "a", nickname: "Alice" }], streams: [{ streamId: "a-stream", ownerSessionId: "a", nickname: "Alice", status: "live" }] };
const sample = (values: Partial<ViewerDiagnostics>): ViewerDiagnostics => ({ packetLossPercent: 0, iceRttMs: 20, jitterMs: 2, ...values }) as ViewerDiagnostics;

it("RoomChangesReportOtherPeopleAndBroadcastsButNeverYourOwn", () => {
  const next: RoomSnapshot = { roomId: "room", revision: 2, participants: [{ sessionId: "me", nickname: "Renamed" }, { sessionId: "b", nickname: "Bob" }],
    streams: [{ streamId: "b-stream", ownerSessionId: "b", nickname: "Bob", status: "live" }, { streamId: "mine", ownerSessionId: "me", nickname: "Renamed", status: "live" }] };
  expect(roomChanges(room, next, "me")).toEqual([
    { kind: "joined", nickname: "Bob" }, { kind: "left", nickname: "Alice" }, { kind: "started", nickname: "Bob" }, { kind: "stopped", nickname: "Alice" },
  ]);
  expect(roomChanges(room, room, "me")).toEqual([]);
});
it("ElapsedTimeAndNicknameColorsAreStable", () => {
  expect([0, 75, 3725].map(formatElapsed)).toEqual(["0:00", "1:15", "1:02:05"]);
  expect(nicknameHue("Alice")).toBe(nicknameHue(" Alice "));
  for (const name of ["", "Alice", "新名字", "🎮"]) { expect(nicknameHue(name)).toBeGreaterThanOrEqual(0); expect(nicknameHue(name)).toBeLessThan(360); }
});
it("SignalLevelFollowsTheWorstMeasurement", () => {
  expect(signalLevel(sample({}))).toBe("excellent");
  expect(signalLevel(sample({ packetLossPercent: null, iceRttMs: null, jitterMs: null }))).toBe("excellent");
  expect(signalLevel(sample({ iceRttMs: 90 }))).toBe("good");
  expect(signalLevel(sample({ jitterMs: 35 }))).toBe("fair");
  expect(signalLevel(sample({ packetLossPercent: 6, iceRttMs: 10 }))).toBe("poor");
});
it("ActivityAppearsForLaterSnapshotsOnlyAndExpires", async () => {
  api.me.mockResolvedValue({ sessionId: "me", expiresAt: "later", room });
  render(<RoomPage />); await screen.findByText("Me · you");
  expect(screen.queryByText(/joined the room|started sharing/)).toBeNull();
  expect(document.title).toBe("(1) PlayKross · Room");
  vi.useFakeTimers();
  const changed = api.watchRoom.mock.calls[0]![0];
  act(() => changed({ ...room, revision: 2, participants: [...room.participants, { sessionId: "b", nickname: "Bob" }], streams: [] }));
  expect(screen.getByText("Bob joined the room")).toBeDefined(); expect(screen.getByText("Alice stopped sharing")).toBeDefined();
  expect(document.title).toBe("PlayKross · Room");
  fireEvent.click(screen.getByText("Bob joined the room")); expect(screen.queryByText("Bob joined the room")).toBeNull();
  act(() => { vi.advanceTimersByTime(ACTIVITY_VISIBLE_MS); });
  expect(screen.queryByText("Alice stopped sharing")).toBeNull();
});
it("BroadcastersAreMarkedLiveInThePeopleList", async () => {
  api.me.mockResolvedValue({ sessionId: "me", expiresAt: "later", room });
  const view = render(<RoomPage />); await screen.findByText("Me · you");
  const rows = [...view.container.querySelectorAll(".participant")];
  expect(rows.map(row => row.querySelector(".participant-live") !== null)).toEqual([false, true]);
  expect(screen.getByText("1 live")).toBeDefined();
});
it("TheLastJoinedNicknameIsOfferedAgain", async () => {
  history.replaceState(null, "", "/#invite=code");
  const { RoomApiError } = await import("../src/api/roomApi");
  api.me.mockRejectedValue(new RoomApiError(401));
  api.join.mockResolvedValue({ roomId: "room", sessionId: "me", sessionToken: "t", expiresAt: "later", room });
  const first = render(<RoomPage />);
  const input = await screen.findByLabelText("Nickname") as HTMLInputElement; expect(input.value).toBe("");
  fireEvent.change(input, { target: { value: "Vitor" } }); fireEvent.click(screen.getByRole("button", { name: "Join room" }));
  await waitFor(() => expect(api.join).toHaveBeenCalledWith("code", "Vitor", expect.any(AbortSignal)));
  await screen.findByText("Me · you"); first.unmount();
  render(<RoomPage />);
  expect((await screen.findByLabelText("Nickname") as HTMLInputElement).value).toBe("Vitor");
});
it("SnapshotAndPictureInPictureAppearOnlyWhereTheyCanWork", async () => {
  vi.spyOn(HTMLMediaElement.prototype, "play").mockResolvedValue(); vi.spyOn(HTMLMediaElement.prototype, "pause").mockImplementation(() => {});
  const getPlayback = vi.fn(() => new Promise<PlaybackGrant>(() => {}));
  const view = render(<StreamPlayer streamId="a" nickname="Alice" getPlayback={getPlayback} />);
  expect(screen.queryByRole("button", { name: "Save snapshot" })).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Watch stream" }));
  expect((screen.getByRole("button", { name: "Save snapshot" }) as HTMLButtonElement).disabled).toBe(true);
  expect(screen.queryByRole("button", { name: "Picture in picture" })).toBeNull();
  act(() => { fireEvent.playing(view.container.querySelector("video")!); });
  expect((screen.getByRole("button", { name: "Save snapshot" }) as HTMLButtonElement).disabled).toBe(false);
  view.unmount();
  window.playkrossPlaybackAudioBlocked = false;
  Object.defineProperty(document, "pictureInPictureEnabled", { configurable: true, value: true });
  try {
    render(<StreamPlayer streamId="a" nickname="Alice" getPlayback={getPlayback} />);
    fireEvent.click(screen.getByRole("button", { name: "Watch stream" }));
    expect(screen.queryByRole("button", { name: "Save snapshot" })).toBeNull();
    expect(screen.getByRole("button", { name: "Picture in picture" })).toBeDefined();
  } finally { Reflect.deleteProperty(document, "pictureInPictureEnabled"); }
});
