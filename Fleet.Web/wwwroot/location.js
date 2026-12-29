window.chargerLocation = () => new Promise(resolve => {
    if (!window.isSecureContext) {
        resolve({ error: "insecure" });
        return;
    }
    if (!navigator.geolocation) {
        resolve({ error: "unsupported" });
        return;
    }
    navigator.geolocation.getCurrentPosition(
        ({ coords }) => resolve({ latitude: coords.latitude, longitude: coords.longitude }),
        ({ code }) => resolve({ error: code === 1 ? "denied" : code === 3 ? "timeout" : "unavailable" }),
        { timeout: 8000, maximumAge: 30000 }
    );
});
