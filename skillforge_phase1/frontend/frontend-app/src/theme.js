const themeCookie = document.cookie
    .split('; ')
    .find((entry) => entry.startsWith('skillforge-theme='))
    ?.split('=')[1];

const savedTheme = themeCookie === 'light' || themeCookie === 'dark'
    ? themeCookie
    : (window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');

document.documentElement.dataset.theme = savedTheme;

const updateThemeLogos = (theme) => {
    document.querySelectorAll('[data-theme-logo]').forEach((logo) => {
        logo.src = theme === 'dark' ? logo.dataset.darkSrc : logo.dataset.lightSrc;
    });
};

updateThemeLogos(savedTheme);

document.querySelectorAll('[data-theme-toggle]').forEach((button) => {
    const updateLabel = () => {
        const isDark = document.documentElement.dataset.theme === 'dark';
        button.textContent = isDark ? '☀ Light mode' : '☾ Dark mode';
        button.setAttribute('aria-label', isDark ? 'Switch to light theme' : 'Switch to dark theme');
        button.setAttribute('aria-pressed', String(isDark));
    };

    updateLabel();
    button.addEventListener('click', () => {
        const nextTheme = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark';
        document.documentElement.dataset.theme = nextTheme;
        updateThemeLogos(nextTheme);
        document.cookie = `skillforge-theme=${nextTheme}; path=/; max-age=31536000; SameSite=Lax`;
        updateLabel();
    });
});
