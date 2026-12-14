import type { ChatMessage } from "./api";
import { trimChatHistory } from "./limits";

const msg = (content: string, role: ChatMessage["role"] = "user"): ChatMessage => ({
  role,
  content,
});

describe("trimChatHistory", () => {
  it("keeps everything that fits", () => {
    const history = [msg("a"), msg("b", "assistant")];
    expect(trimChatHistory(history, 20, 10000)).toEqual(history);
  });

  it("keeps the most recent messages up to the count limit", () => {
    const history = [msg("1"), msg("2"), msg("3"), msg("4")];
    expect(trimChatHistory(history, 2, 10000)).toEqual([msg("3"), msg("4")]);
  });

  it("drops the oldest messages to stay within the character limit", () => {
    const history = [msg("aaaa"), msg("bbbb"), msg("cccc")];
    expect(trimChatHistory(history, 20, 9)).toEqual([msg("bbbb"), msg("cccc")]);
  });

  it("stops at the first message that does not fit, keeping the history contiguous", () => {
    const history = [msg("a"), msg("bbbbbbbbbb"), msg("c")];
    expect(trimChatHistory(history, 20, 5)).toEqual([msg("c")]);
  });

  it("returns nothing when the newest message alone is too long", () => {
    expect(trimChatHistory([msg("too long")], 20, 3)).toEqual([]);
  });
});
