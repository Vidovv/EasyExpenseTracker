(() => {
    const preferenceKey = "eet-theme";
    const root = document.documentElement;
    let preference;
    try {
        preference = localStorage.getItem(preferenceKey);
    } catch {
        // Keep the default theme if browser storage is unavailable.
    }

    root.dataset.bsTheme = preference === "light" ? "light" : "dark";

    document.addEventListener("DOMContentLoaded", () => {
        const buttons = document.querySelectorAll("[data-theme-toggle]");

        function updateButtons() {
            const label = root.dataset.bsTheme === "light" ? "Ciemny motyw" : "Jasny motyw";
            for (const button of buttons) {
                button.textContent = label;
                button.hidden = false;
            }
        }

        for (const button of buttons) {
            button.addEventListener("click", () => {
                const theme = root.dataset.bsTheme === "light" ? "dark" : "light";
                root.dataset.bsTheme = theme;
                updateButtons();
                try {
                    localStorage.setItem(preferenceKey, theme);
                } catch {
                    // The current page still uses the selected theme.
                }
            });
        }
        updateButtons();
    });
})();
