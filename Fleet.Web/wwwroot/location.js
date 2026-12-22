window.chargerLocation = () => new Promise((resolve, reject) => {
    if (!navigator.geolocation) {
        reject(new Error("Geolocation unavailable"));
        return;
    }
    navigator.geolocation.getCurrentPosition(
        ({ coords }) => resolve([coords.latitude, coords.longitude]),
        error => reject(new Error(error.message)),
        { timeout: 8000, maximumAge: 30000 }
    );
});
