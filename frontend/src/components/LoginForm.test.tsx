import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import { LoginForm } from "@/components/LoginForm";

describe("LoginForm", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("renders username, password inputs and sign-in button", () => {
    render(<LoginForm onLogin={vi.fn()} />);

    expect(screen.getByRole("heading", { name: /sign in/i })).toBeInTheDocument();
    expect(screen.getByLabelText(/username/i)).toBeInTheDocument();
    expect(screen.getByLabelText(/password/i)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /sign in/i })).toBeInTheDocument();
  });

  it("shows an error message when login API fails", async () => {
    vi.spyOn(global, "fetch").mockResolvedValueOnce({
      ok: false,
      json: async () => ({ detail: "Invalid username or password" }),
    } as Response);

    const handleLogin = vi.fn();
    render(<LoginForm onLogin={handleLogin} />);

    await userEvent.type(screen.getByLabelText(/username/i), "wronguser");
    await userEvent.type(screen.getByLabelText(/password/i), "wrongpass");
    await userEvent.click(screen.getByRole("button", { name: /sign in/i }));

    expect(
      await screen.findByRole("alert")
    ).toHaveTextContent(/invalid username or password/i);
    expect(handleLogin).not.toHaveBeenCalled();
  });

  it("calls onLogin with the session when login API succeeds", async () => {
    const session = { username: "user", token: "jwt", expiresAt: "2099-01-01T00:00:00Z" };
    vi.spyOn(global, "fetch").mockResolvedValueOnce({
      ok: true,
      json: async () => session,
    } as Response);

    const handleLogin = vi.fn();
    render(<LoginForm onLogin={handleLogin} />);

    await userEvent.type(screen.getByLabelText(/username/i), "user");
    await userEvent.type(screen.getByLabelText(/password/i), "password");
    await userEvent.click(screen.getByRole("button", { name: /sign in/i }));

    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(handleLogin).toHaveBeenCalledWith(session);
  });

  it("populates inputs when clicking the Demo login button", async () => {
    render(<LoginForm onLogin={vi.fn()} />);

    const demoButton = screen.getByRole("button", { name: /demo login/i });
    await userEvent.click(demoButton);

    expect(screen.getByLabelText(/username/i)).toHaveValue("user");
    expect(screen.getByLabelText(/password/i)).toHaveValue("password");
  });
});

describe("LoginForm registration", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("switches to the create-account form and back", async () => {
    render(<LoginForm onLogin={vi.fn()} />);

    await userEvent.click(screen.getByRole("button", { name: /create an account/i }));
    expect(screen.getByRole("heading", { name: /create account/i })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /demo login/i })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: /^sign in$/i }));
    expect(screen.getByRole("heading", { name: /sign in/i })).toBeInTheDocument();
  });

  it("registers and calls onLogin with the new session", async () => {
    const session = { username: "newbie", token: "jwt", expiresAt: "2099-01-01T00:00:00Z" };
    vi.spyOn(global, "fetch").mockResolvedValueOnce({
      ok: true,
      status: 201,
      json: async () => session,
    } as Response);
    const handleLogin = vi.fn();
    render(<LoginForm onLogin={handleLogin} />);

    await userEvent.click(screen.getByRole("button", { name: /create an account/i }));
    await userEvent.type(screen.getByLabelText(/username/i), "newbie");
    await userEvent.type(screen.getByLabelText(/password/i), "long-password");
    await userEvent.click(screen.getByRole("button", { name: /^create account$/i }));

    expect(global.fetch).toHaveBeenCalledWith(
      "/api/auth/register",
      expect.objectContaining({
        method: "POST",
        body: JSON.stringify({ username: "newbie", password: "long-password", locale: "en" }),
      })
    );
    expect(handleLogin).toHaveBeenCalledWith(session);
  });

  it("shows the API error when the username is taken", async () => {
    vi.spyOn(global, "fetch").mockResolvedValueOnce({
      ok: false,
      status: 409,
      json: async () => ({ detail: "That username is already taken." }),
    } as Response);
    const handleLogin = vi.fn();
    render(<LoginForm onLogin={handleLogin} />);

    await userEvent.click(screen.getByRole("button", { name: /create an account/i }));
    await userEvent.type(screen.getByLabelText(/username/i), "user");
    await userEvent.type(screen.getByLabelText(/password/i), "long-password");
    await userEvent.click(screen.getByRole("button", { name: /^create account$/i }));

    expect(await screen.findByRole("alert")).toHaveTextContent(/already taken/i);
    expect(handleLogin).not.toHaveBeenCalled();
  });
});
