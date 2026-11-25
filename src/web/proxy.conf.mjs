// Adresse der API kommt aus der Aspire-Service-Discovery.
const target = process.env['services__api__https__0'];
if (!target) throw new Error('API-Adresse fehlt: Anwendung über den AppHost starten.');

// secure: false betrifft nur die lokale Strecke Dev-Server -> API.
export default { '/api': { target, secure: false, changeOrigin: false } };
