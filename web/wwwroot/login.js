"use strict";

const form = document.querySelector("#login");
const password = document.querySelector("#password");
const button = form.querySelector("button");
const statusLine = document.querySelector("#login-status");

form.addEventListener("submit", async event => {
  event.preventDefault();
  button.disabled = true;
  statusLine.textContent = "";
  try {
    const response = await fetch("/login", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ password: password.value })
    });
    if (response.ok) {
      location.reload();
      return;
    }
    statusLine.textContent = response.status === 401 ? "That password did not match." :
      response.status === 429 ? "Too many attempts. Try again in a minute." : "Sign-in is temporarily unavailable.";
  } catch {
    statusLine.textContent = "The simulator is temporarily unreachable.";
  } finally {
    button.disabled = false;
    password.select();
  }
});
