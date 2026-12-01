document.querySelectorAll("[data-password-toggle]").forEach(button => {
    button.addEventListener("click", () => {
        const input = document.getElementById(button.getAttribute("aria-controls"));
        if (!input) return;

        const showPassword = input.type === "password";
        input.type = showPassword ? "text" : "password";
        button.textContent = showPassword ? "Ukryj hasło" : "Pokaż hasło";
    });
});

const accountMenu = document.querySelector(".eet-account");
if (accountMenu) {
    document.addEventListener("click", event => {
        if (accountMenu.open && !accountMenu.contains(event.target)) {
            accountMenu.open = false;
        }
    });
    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && accountMenu.open) {
            accountMenu.open = false;
            accountMenu.querySelector("summary").focus();
        }
    });
}
