// wwwroot/app.js
window.StrategyMate = {
    /**
     * Convert a Unix timestamp (milliseconds) to a Persian (Jalali) date string.
     * Uses Intl.DateTimeFormat with the 'fa-IR-u-ca-persian' locale.
     */
    toPersianDate: function (timestamp) {
        if (timestamp === null || timestamp === undefined) return "";

        const date = new Date(timestamp);

        // 'fa-IR-u-ca-persian' forces the Persian calendar.
        const formatter = new Intl.DateTimeFormat('fa-IR-u-ca-persian', {
            year: 'numeric',
            month: '2-digit',
            day: '2-digit',
        });

        return formatter.format(date);
    }
};