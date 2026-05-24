/**
 * Tarayıcı konumunu alır; başarıda onSuccess(lat, lon) çağrılır.
 * onError verilirse uyarıdan sonra onError(error) çağrılır (ör. yükleme durdurma).
 */
function getLocation(onSuccess, onError) {
  if (!navigator.geolocation) {
    alert("Tarayıcınız konum desteklemiyor.");
    if (typeof onError === "function") onError(new Error("unsupported"));
    return;
  }

  navigator.geolocation.getCurrentPosition(
    (position) => {
      const lat = position.coords.latitude;
      const lon = position.coords.longitude;
      onSuccess(lat, lon);
    },
    (error) => {
      switch (error.code) {
        case error.PERMISSION_DENIED:
          alert("Konum izni reddedildi.");
          break;
        case error.POSITION_UNAVAILABLE:
          alert("Konum bilgisi alınamadı.");
          break;
        case error.TIMEOUT:
          alert("Konum isteği zaman aşımına uğradı.");
          break;
        default:
          alert("Konum alınamadı.");
      }
      if (typeof onError === "function") onError(error);
    },
    { enableHighAccuracy: true, timeout: 10000, maximumAge: 60000 }
  );
}
