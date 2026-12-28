const instances = new WeakMap();
const colors = {Available: "#00846a", Charging: "#2754c5", Faulted: "#b64a20", Offline: "#677483"};

function notifyMapEvent(state, name, value) {
    if (state.element.isConnected) {
        state.events.invokeMethodAsync(name, value).catch(error => {
            if (state.element.isConnected) console.error(error);
        });
    }
}

function setSelectedMarker(state, id) {
    const previous = state.chargerMarkers.get(state.selected);
    previous?.setStyle({color: "white", weight: 3});
    if (state.selected !== id) previous?.closePopup();
    state.selected = id;
    const marker = state.chargerMarkers.get(id);
    marker?.setStyle({color: "#102c28", weight: 5});
    return marker;
}

function scheduleViewportUpdate(state) {
    if (state.updatePending) return;
    state.updatePending = true;
    requestAnimationFrame(() => {
        state.updatePending = false;
        if (!state.element.isConnected) return;
        const bounds = state.map.getBounds();
        const ids = Array.from(state.chargerMarkers)
            .filter(([, marker]) => bounds.contains(marker.getLatLng()))
            .map(([id]) => id).sort();
        if (state.selected && !ids.includes(state.selected)) setSelectedMarker(state, null);
        const key = JSON.stringify(ids);
        if (key === state.visibleKey) return;
        state.visibleKey = key;
        notifyMapEvent(state, "UpdateViewport", ids);
    });
}

function selectCharger(state, id) {
    const marker = setSelectedMarker(state, id);
    if (!marker) return;
    marker.openPopup();
    notifyMapEvent(state, "SelectMapStation", id);
}

window.renderChargerMap = (element, lat, lng, chargers, events) => {
    if (!window.L) return false;
    let state = instances.get(element);
    if (!state) {
        const map = L.map(element, {scrollWheelZoom: false}).setView([lat, lng], 13);
        L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
            maxZoom: 19, attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
        }).addTo(map);
        state = {element, events, map, markers: L.layerGroup().addTo(map), chargerMarkers: new Map()};
        instances.set(element, state);
        map.on("moveend zoomend resize", () => scheduleViewportUpdate(state));
    }
    const {map, markers, chargerMarkers} = state;
    const key = JSON.stringify([lat, lng, chargers]);
    if (key === state.key) return true;
    state.key = key;
    const popupWasOpen = chargerMarkers.get(state.selected)?.isPopupOpen();
    markers.clearLayers();
    chargerMarkers.clear();
    const position = lat + "," + lng;
    if (position !== state.position) map.setView([lat, lng], 13);
    state.position = position;
    L.circleMarker([lat, lng], {radius: 8, color: "white", weight: 3, fillColor: "#2976ea", fillOpacity: 1})
        .bindTooltip("Search location").addTo(markers);
    for (const charger of chargers) {
        const label = document.createElement("div");
        const title = document.createElement("strong");
        title.textContent = charger.name;
        const link = document.createElement("a");
        link.href = "https://www.google.com/maps/dir/?api=1&destination=" + charger.latitude + "," + charger.longitude;
        link.textContent = "Directions";
        label.append(title, document.createElement("br"), charger.status + " · " + charger.kilowatts + " kW", document.createElement("br"), link);
        const marker = L.circleMarker([charger.latitude, charger.longitude], {
            radius: 11, color: "white", weight: 3, fillColor: colors[charger.status] ?? colors.Offline, fillOpacity: 1
        }).addTo(markers);
        // Keep opening a popup from changing which stations are in the viewport.
        marker.bindPopup(label, {autoPan: false});
        marker.on("click", () => selectCharger(state, charger.id));
        chargerMarkers.set(charger.id, marker);
    }
    if (!state.fitted && chargers.length && Math.abs(lat - 37.779) < .05 && Math.abs(lng + 122.419) < .05) {
        map.fitBounds([[lat, lng], ...chargers.map(c => [c.latitude, c.longitude])], {padding: [24, 24], maxZoom: 14});
        state.fitted = true;
    }
    const selectedMarker = setSelectedMarker(state, state.selected);
    if (popupWasOpen) selectedMarker?.openPopup();
    scheduleViewportUpdate(state);
    return true;
};

window.showChargerOnMap = (element, id) => {
    const state = instances.get(element);
    const marker = state?.chargerMarkers.get(id);
    if (!marker || !state.map.getBounds().contains(marker.getLatLng())) return;
    element.scrollIntoView({block: "nearest"});
    selectCharger(state, id);
};
