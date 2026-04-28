if (!window.localStorageHelpers) {
    window.localStorageHelpers = {
        hasItem: function (key) {
            return localStorage.hasItem(key);
        },
        getItemAll: function (prefix) {
            var result = {};
            for (var i = 0; i < localStorage.length; i++) {
                var key = localStorage.key(i);
                if (key && key.startsWith(prefix)) {
                    result[key] = localStorage.getItem(key);
                }
            }
            return result;
        }
    };
}