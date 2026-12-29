import { TestBed } from '@angular/core/testing';
import { ENTORNO, Entorno } from '@nucleo/configuracion/entorno';
import { cargarEntorno, conBanderas, configuracionDeArranque } from './banderas-instalacion';

// IT-589 (SPEC-DEMO-001, DEC-269 y DEC-270). Literales propios: no se apoya en entorno.ts, que `ng test` sustituye.
const COMPILADO: Entorno = {
  urlApi: '/api/v1',
  tokenTerminal: null,
  banderas: { taller: false, fis: false, venPos: true, core002: true, pcConParDeClaves: true },
};

const responde = (cuerpo: string, status = 200): typeof fetch =>
  (() => Promise.resolve(new Response(cuerpo, { status }))) as typeof fetch;

describe('Banderas de la instalación (IT-589)', () => {
  it('con el archivo de la demo enciende taller y fis y no toca lo demás', async () => {
    const e = await cargarEntorno(COMPILADO, responde('{"banderas":{"taller":true,"fis":true}}'));
    expect(e.banderas).toEqual({ ...COMPILADO.banderas, taller: true, fis: true });
    expect(COMPILADO.banderas?.taller).toBe(false);
  });

  it('también apaga una pantalla conocida', () => {
    expect(conBanderas(COMPILADO, { banderas: { venPos: false } }).banderas?.venPos).toBe(false);
  });

  it('AC-1123-2: apaga taller aunque lo compilado lo traiga encendido', async () => {
    const encendido: Entorno = { ...COMPILADO, banderas: { ...COMPILADO.banderas, taller: true } };
    const e = await cargarEntorno(encendido, responde('{"banderas":{"taller":false}}'));
    expect(e.banderas?.taller).toBe(false);
    expect(encendido.banderas?.taller).toBe(true);
  });

  // Mutación 2: sin archivo o con uno inválido la aplicación arranca con lo compilado.
  const invalidos: [string, typeof fetch][] = [
    ['sin archivo (404)', responde('no', 404)],
    ['404 con un cuerpo de banderas', responde('{"banderas":{"taller":true}}', 404)],
    ['sin archivo: el servidor responde index.html', responde('<!doctype html><html></html>')],
    ['vacío', responde('')],
    ['JSON roto', responde('{"banderas":')],
    ['null', responde('null')],
    ['lista', responde('[true]')],
    ['banderas nulas', responde('{"banderas":null}')],
    ['banderas en lista', responde('{"banderas":["taller"]}')],
    ['una bandera que no es booleana', responde('{"banderas":{"fis":true,"taller":"true"}}')],
    ['la red falla', (() => Promise.reject(new TypeError('red'))) as typeof fetch],
    [
      'la red falla de golpe',
      (() => {
        throw new TypeError('red');
      }) as typeof fetch,
    ],
  ];
  for (const [nombre, pedir] of invalidos) {
    it(`${nombre}: valen las compiladas`, async () => {
      await expect(cargarEntorno(COMPILADO, pedir)).resolves.toEqual(COMPILADO);
    });
  }

  // Mutación 3: el archivo solo cambia banderas de pantallas conocidas.
  it('no cambia la API, el token, las banderas de identidad o seguridad ni crea banderas nuevas', async () => {
    const e = await cargarEntorno(
      COMPILADO,
      responde(
        JSON.stringify({
          urlApi: 'https://otro.ejemplo/api',
          tokenTerminal: 'ajeno',
          banderas: {
            urlApi: 'https://otro.ejemplo/api',
            core002: false,
            pcConParDeClaves: false,
            verificarParaDesbloquear: false,
            desconocida: true,
            fis: true,
          },
        }),
      ),
    );
    expect(e).toEqual({ ...COMPILADO, banderas: { ...COMPILADO.banderas, fis: true } });
  });

  it('pide banderas.json de la raíz, sin caché y con tope de tiempo', async () => {
    let pedido: [string, RequestInit] | undefined;
    await cargarEntorno(COMPILADO, ((url: URL, opciones: RequestInit) => {
      pedido = [String(url), opciones];
      return Promise.resolve(new Response('{}'));
    }) as typeof fetch);
    expect(pedido?.[0]).toBe(new URL('/banderas.json', document.baseURI).href);
    expect(pedido?.[1].cache).toBe('no-store');
    expect(pedido?.[1].signal).toBeInstanceOf(AbortSignal);
  });

  it('la configuración de arranque entrega a la aplicación el entorno efectivo', async () => {
    const config = await configuracionDeArranque(
      { providers: [{ provide: ENTORNO, useValue: COMPILADO }] },
      COMPILADO,
      responde('{"banderas":{"taller":true}}'),
    );
    TestBed.configureTestingModule({ providers: config.providers });
    expect(TestBed.inject(ENTORNO).banderas?.taller).toBe(true);
  });
});
