// @ts-check
// Correspondencias explicitas do Recalque 49; veja proveniencia.json.
/** @type {Record<string, Record<number, string>>} */
const mapa = {
  "Fortlev": {
    "500": "fortlev-t500.webp",
    "1000": "fortlev-t500.webp",
    "1500": "fortlev-c1500.webp",
    "2000": "fortlev-t2000.webp",
    "3000": "fortlev-t2000.webp",
    "5000": "fortlev-t5000.webp",
    "7500": "fortlev-c7500.webp",
    "10000": "fortlev-t10000.webp",
    "15000": "fortlev-t10000.webp",
    "20000": "fortlev-t20000.webp",
    "30000": "fortlev-t30000.webp"
  },
  "Acqualimp": {
    "500": "acqualimp-c500.webp",
    "1000": "acqualimp-c1000.webp",
    "1500": "acqualimp-c1500.webp",
    "1750": "acqualimp-c1750.webp",
    "2500": "acqualimp-c2500.webp",
    "3000": "acqualimp-t3000.webp",
    "5000": "acqualimp-t5000.webp",
    "7500": "acqualimp-t7500.webp",
    "10000": "acqualimp-t10000.webp",
    "15000": "acqualimp-t15000.webp",
    "20000": "acqualimp-t20000.webp"
  },
  "Bakof Tec": {
    "500": "bakof-poli.webp",
    "750": "bakof-poli.webp",
    "1000": "bakof-poli.webp",
    "1500": "bakof-poli.webp",
    "2000": "bakof-poli.webp",
    "3000": "bakof-poli.webp",
    "5000": "bakof-poli.webp",
    "7000": "bakof-fibra.webp",
    "7500": "bakof-poli.webp",
    "10000": "bakof-poli.webp",
    "12000": "bakof-fibra.webp",
    "15000": "bakof-fibra.webp",
    "20000": "bakof-fibra.webp",
    "25000": "bakof-fibra.webp",
    "30000": "bakof-fibra.webp"
  },
  "Fortlev · Tanque Slim": {
    "600": "especial-slim600.webp"
  },
  "Fortlev · Cisterna": {
    "3000": "fortlev-t2000.webp",
    "5000": "fortlev-t5000.webp"
  },
  "Fortlev · Cisterna Estrutural": {},
  "Acqualimp · Cisterna": {
    "3000": "especial-acq3000.webp",
    "5000": "especial-acq5000.webp",
    "10000": "especial-acq10000.webp"
  },
  "Bakof Tec · Cisterna vertical": {
    "2000": "bakof-cistvert.webp",
    "3000": "bakof-cistvert.webp",
    "5000": "bakof-cistvert.webp",
    "7000": "bakof-cistvert.webp",
    "7500": "bakof-cistvert.webp",
    "10000": "bakof-cistvert.webp",
    "12000": "bakof-cistvert.webp",
    "15000": "bakof-cistvert.webp",
    "20000": "bakof-cistvert.webp",
    "25000": "bakof-cistvert.webp"
  },
  "Bakof Tec · Cisterna horizontal": {
    "2500": "bakof-cisthoriz.webp",
    "5000": "bakof-cisthoriz.webp",
    "7500": "bakof-cisthoriz.webp",
    "10000": "bakof-cisthoriz.webp",
    "15000": "bakof-cisthoriz.webp",
    "20000": "bakof-cisthoriz.webp",
    "25000": "bakof-cisthoriz.webp",
    "30000": "bakof-cisthoriz.webp",
    "35000": "bakof-cisthoriz.webp",
    "40000": "bakof-cisthoriz.webp",
    "45000": "bakof-cisthoriz.webp",
    "50000": "bakof-cisthoriz.webp"
  }
};
export const imagensTanques = Object.freeze(Object.fromEntries(Object.entries(mapa).map(([marca, volumes]) => [marca, Object.freeze(volumes)])));
