window.StrategyMate = {
    /**
     * Convert a Unix timestamp (milliseconds) to a Persian (Jalali) date string.
     */
    toPersianDate: function (timestamp) {
        if (timestamp === null || timestamp === undefined) return "";

        const date = new Date(timestamp);
        const formatter = new Intl.DateTimeFormat('fa-IR-u-ca-persian', {
            year: 'numeric',
            month: '2-digit',
            day: '2-digit',
        });
        return formatter.format(date);
    },

    /**
     * Convert a Gregorian (year, month, day) triple to a Persian date string.
     * Useful when the chart passes a yyyy-MM-dd string instead of a timestamp.
     */
    gregorianToPersian: function (year, month, day) {
        const date = new Date(Number(year), Number(month) - 1, Number(day));
        return this.toPersianDate(date.getTime());
    }
};