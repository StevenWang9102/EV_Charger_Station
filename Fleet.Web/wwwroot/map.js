const instances = new WeakMap();
window.renderChargerMap = (element, lat, lng, chargers, selected, locationRevision = 0) => {
    if (!window.L) return false;
    let state = instances.get(element);
    if (!state) {
        const map = L.map(element, {scrollWheelZoom: false}).setView([lat, lng], 13);
        L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
            maxZoom: 19, attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
        }).addTo(map);
        state = {map, markers: L.layerGroup().addTo(map)};
        instances.set(element, state);
    }
    const {map, markers} = state;
    const key = JSON.stringify([lat, lng, selected, locationRevision, chargers]);
    if (key === state.key) return true;
    state.key = key;
    markers.clearLayers();
    const position = [lat, lng, locationRevision].join(",");
    if (position !== state.position) map.setView([lat, lng], 13);
    state.position = position;
    L.circleMarker([lat, lng], {radius: 8, color: "white", weight: 3, fillColor: "#2976ea", fillOpacity: 1})
        .bindTooltip("Search location").addTo(markers);
    const colors = {Available: "#00846a", Charging: "#2754c5", Faulted: "#b64a20", Offline: "#677483"};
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
        }).bindPopup(label).addTo(markers);
        if (charger.id === selected) {
            if (state.selected !== selected) {
                map.setView([charger.latitude, charger.longitude], 15);
                element.scrollIntoView({block: "nearest"});
            }
            marker.openPopup();
        }
    }
    state.selected = selected;
    if (!selected && !locationRevision && !state.fitted && chargers.length) {
        const region = chargers.filter(c => map.distance([lat, lng], [c.latitude, c.longitude]) <= 700000);
        if (region.length) {
            map.fitBounds([[lat, lng], ...region.map(c => [c.latitude, c.longitude])], {padding: [24, 24], maxZoom: 14});
            state.fitted = true;
        }
    }
    return true;
};
