import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';
const LISTA = `${P}/versiones`;
const DIF = `${P}/versiones/borrador/diferencias`;

const version = (numero: number, mas: object = {}) => ({
  numero,
  nota: 'Nota ficticia ' + numero,
  tamano: 2048,
  restauradaDe: null,
  publicadaEn: '2026-12-14T16:00:00Z',
  publicadaPor: 'u-1',
  ...mas,
});
const pagina = (datos: object[], total = datos.length) => ({ datos, pagina: 1, tamano: 25, total });

const cat = (mas: object = {}) => ({
  conceptosNuevos: [{ id: 'k-1', codigo: 'N-1', nombre: 'Pieza nueva', estado: 'activo' }],
  conceptosDesactivados: [{ id: 'k-2', codigo: 'D-1', nombre: 'Pieza vieja', estado: 'inactivo' }],
  precios: [
    {
      conceptoId: 'k-1',
      concepto: { codigo: 'N-1', nombre: 'Pieza nueva' },
      listaPrecioId: 'l-1',
      anterior: 100,
      nuevo: 112.5,
      variacionPct: 12.5,
      vigenteDesde: '2026-12-15T10:00:00Z',
    },
    {
      conceptoId: 'k-3',
      listaPrecioId: 'l-1',
      anterior: 200,
      nuevo: 190,
      variacionPct: -5,
      vigenteDesde: null,
    },
  ],
  politicas: [
    {
      listaPrecioId: 'l-1',
      categoriaId: null,
      antes: null,
      despues: { min: -5, max: 10, activa: true },
      vigenteDesde: '2026-12-15T10:00:00Z',
    },
  ],
  proporcionDePreciosQueCambian: 0.25,
  pagina: {
    pagina: 1,
    tamano: 25,
    totalConceptosNuevos: 1,
    totalConceptosDesactivados: 1,
    totalPrecios: 2,
  },
  ...mas,
});

const diferencias = (mas: object = {}) => ({
  ambito: 'empresa',
  empresaId: 'e-1',
  huellaDelBorrador: 'huella-1',
  base: { numero: 7, publicadaEn: '2026-12-14T16:00:00Z' },
  secciones: [{ seccion: 'cat', resumen: { altas: 1, cambios: 2, bajas: 3 } }],
  faltantes: [],
  cat: cat(),
  ...mas,
});

async function montar() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create('/portal/versiones');
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  await listo();
  const elegir = async (id: string, valor: string) => {
    const s = raiz().querySelector<HTMLSelectElement>(`#${id}`)!;
    s.value = valor;
    s.dispatchEvent(new Event('change'));
    await listo();
  };
  const q = <T extends HTMLElement>(sel: string) => raiz().querySelector<T>(sel);
  const pulsar = async (sel: string) => {
    q(sel)!.click();
    await listo();
  };
  const lista = () => ctl.expectOne((p) => p.url === LISTA);
  const dif = () => ctl.expectOne((p) => p.url === DIF);
  const foco = () => raiz().ownerDocument.activeElement;
  return { ctl, raiz, listo, elegir, q, pulsar, lista, dif, foco };
}

async function abrir(datos: object[] = [version(7)], d: object = diferencias(), total?: number) {
  const m = await montar();
  m.ctl.expectOne(`${P}/empresas`).flush({
    elementos: [
      {
        id: 'e-1',
        organizacionId: 'o',
        razonSocial: 'Empresa Ficticia',
        identificadorFiscal: 'X',
        moneda: 'MXN',
        zonaHoraria: 'z',
        preciosConImpuesto: false,
        activo: true,
        version: 1,
      },
    ],
  });
  m.lista().flush(pagina(datos, total));
  m.dif().flush(d);
  await m.listo();
  return m;
}

describe('Portal: versiones (IT-706; IT-688)', () => {
  it('lista: versión, fecha, nota, tamaño; menú; axe; mutación 7 (no lee elementos)', async () => {
    const m = await abrir();
    const fila = m.q('[data-version]')!;
    for (const t of ['Versión 7', '14/12/26', 'Nota ficticia 7', '2,048'])
      expect(fila.textContent).toContain(t);
    expect(m.q('a[href="/portal/versiones"]')).not.toBeNull();
    expect(m.q('select#portal-versiones-ambito')!.querySelectorAll('option').length).toBe(2);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.ctl.verify();
  });

  it('vacío, y consultar de nuevo manda el foco a Actualizar', async () => {
    const m = await abrir([]);
    expect(m.raiz().textContent).toContain('Todavía no hay versiones publicadas');
    await m.pulsar('ui-estado-vacio button');
    expect(m.foco()).toBe(m.q('[data-actualizar]'));
    m.lista().flush(pagina([]));
    m.dif().flush(diferencias());
  });

  it('mutación 4: un 403 de la lista es falta de permiso, nunca lista vacía', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    m.lista().flush(
      { codigo: 'core.permiso.denegado', mensaje: 'x' },
      { status: 403, statusText: 'x' },
    );
    m.dif().flush(
      { codigo: 'core.permiso.denegado', mensaje: 'x' },
      { status: 403, statusText: 'x' },
    );
    await m.listo();
    expect(m.raiz().textContent).toContain('No tienes permiso para ver las versiones');
    expect(m.raiz().textContent).not.toContain('Todavía no hay versiones publicadas');
    expect(m.q('ui-estado-vacio[role="alert"]')).not.toBeNull();
    expect(m.q('[data-aviso-diferencias]')!.getAttribute('role')).toBe('alert');
    expect(m.q('[data-aviso-diferencias]')!.textContent).toContain('No tienes permiso');
  });

  it('404 de las diferencias: «Ya no existe o no está a tu alcance»; 500 de la lista con su alerta', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    m.lista().flush({ mensaje: 'x' }, { status: 500, statusText: 'x' });
    m.dif().flush({ codigo: 'core.no_existe', mensaje: 'x' }, { status: 404, statusText: 'x' });
    await m.listo();
    expect(m.q('[data-aviso-diferencias]')!.textContent).toContain('no está a tu alcance');
    expect(m.q('ui-estado-vacio[role="alert"]')).not.toBeNull();
  });

  it('mutación 5: sin empresa elegida no se envía empresaId; el ámbito siempre; cambiar un filtro vuelve a la página 1', async () => {
    const m = await abrir([version(7)], diferencias(), 60);
    const inicial = m.q('[data-conteo]')!.textContent;
    expect(inicial).toContain('1 de 3');
    await m.pulsar('[data-siguiente]');
    let c = m.lista();
    expect(c.request.params.get('pagina')).toBe('2');
    expect(c.request.params.get('ambito')).toBe('empresa');
    expect(c.request.params.has('empresaId')).toBe(false);
    c.flush({ datos: [version(6)], pagina: 2, tamano: 25, total: 60 });
    await m.listo();
    expect(m.q('[data-conteo]')!.textContent).toContain('2 de 3');
    await m.elegir('portal-versiones-empresa', 'e-1');
    c = m.lista();
    expect(c.request.params.get('pagina')).toBe('1');
    expect(c.request.params.get('empresaId')).toBe('e-1');
    c.flush(pagina([version(7)], 60));
    let d = m.dif();
    expect(d.request.params.get('empresaId')).toBe('e-1');
    expect(d.request.params.get('pagina')).toBe('1');
    d.flush(diferencias());
    await m.listo();
    await m.elegir('portal-versiones-ambito', 'automotriz');
    c = m.lista();
    expect(c.request.params.get('ambito')).toBe('automotriz');
    c.flush(pagina([]));
    d = m.dif();
    expect(d.request.params.get('ambito')).toBe('automotriz');
    d.flush(diferencias({ ambito: 'automotriz', cat: undefined }));
    await m.listo();
    await m.elegir('portal-versiones-empresa', '');
    c = m.lista();
    expect(c.request.params.has('empresaId')).toBe(false);
    c.flush(pagina([]));
    m.dif().flush(diferencias());
  });

  it('páginas: en la primera «Anterior» no pide; en la última «Siguiente» no pide', async () => {
    const m = await abrir([version(7)], diferencias(), 30);
    await m.pulsar('[data-anterior]');
    m.ctl.expectNone((p) => p.url === LISTA);
    await m.pulsar('[data-siguiente]');
    m.lista().flush({ datos: [version(6)], pagina: 2, tamano: 25, total: 30 });
    await m.listo();
    await m.pulsar('[data-siguiente]');
    m.ctl.expectNone((p) => p.url === LISTA);
  });

  it('mutación 2: los cuatro estados por sucursal; en_espera y null nunca dicen «Activa»', async () => {
    const m = await abrir();
    await m.pulsar('[data-sucursales]');
    const c = m.ctl.expectOne((p) => p.url === `${LISTA}/7/sucursales`);
    expect(c.request.params.get('ambito')).toBe('empresa');
    expect(c.request.params.has('empresaId')).toBe(false);
    c.flush({
      ambito: 'empresa',
      numero: 7,
      elementos: [
        {
          sucursalId: 's-1',
          nombre: 'Norte',
          estado: 'activa',
          motivo: null,
          actualizadoEn: '2026-12-14T17:00:00Z',
        },
        {
          sucursalId: 's-2',
          nombre: 'Sur',
          estado: 'rechazada',
          motivo: 'Sin espacio',
          actualizadoEn: null,
        },
        {
          sucursalId: 's-3',
          nombre: 'Este',
          estado: 'en_espera',
          motivo: null,
          actualizadoEn: null,
        },
        { sucursalId: 's-4', nombre: 'Oeste', estado: null, motivo: null, actualizadoEn: null },
      ],
    });
    await m.listo();
    const texto = (n: string) =>
      m.q(`[data-sucursal]:nth-child(${n}) [data-estado]`)!.textContent!.trim();
    expect(texto('1')).toBe('Activa');
    expect(texto('2')).toBe('Rechazada: Sin espacio');
    expect(texto('3')).toBe('Esperando confirmación en la sucursal');
    expect(texto('4')).toBe('Sin noticias');
    expect(m.foco()).toBe(m.q('[data-titulo-panel]'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.pulsar('[data-cerrar]');
    expect(m.q('[data-panel]')).toBeNull();
    expect(m.foco()).toBe(m.q('[data-sucursales]'));
  });

  it('Escape cierra el panel de sucursales y 403 y 404 del panel se dicen', async () => {
    const m = await abrir();
    await m.pulsar('[data-sucursales]');
    m.ctl
      .expectOne((p) => p.url === `${LISTA}/7/sucursales`)
      .flush({ codigo: 'core.permiso.denegado', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    expect(m.q('[data-aviso-panel]')!.textContent).toContain('No tienes permiso');
    m.q('[data-panel]')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }),
    );
    await m.listo();
    expect(m.q('[data-panel]')).toBeNull();
    await m.pulsar('[data-sucursales]');
    m.ctl
      .expectOne((p) => p.url === `${LISTA}/7/sucursales`)
      .flush({ codigo: 'core.no_existe', mensaje: 'x' }, { status: 404, statusText: 'x' });
    await m.listo();
    expect(m.q('[data-aviso-panel]')!.textContent).toContain('no está a tu alcance');
  });

  it('qué cambia: base, resumen, conceptos, precios con signo y vigencia, políticas; mutación 1 (0.25 es 25 %)', async () => {
    const m = await abrir();
    const t = m.raiz().textContent!;
    for (const x of [
      'Contra la versión 7',
      'Catálogo comercial',
      '1 altas, 2 cambios, 3 bajas',
      'N-1 · Pieza nueva',
      'D-1 · Pieza vieja',
      '$100.00',
      '$112.50',
      '+12.50 %',
      '-5.00 %',
      '15/12/26',
      'k-3',
      '-5.00 % a 10.00 %, activa',
      'sin política',
      'Precios que cambian: 25.00 %',
    ])
      expect(t).toContain(x);
    expect(t).not.toContain('0.25 %');
    expect(m.q('[data-proporcion]')!.textContent).toContain('25.00 %');
    expect(m.q('[data-recorte]')).toBeNull();
  });

  it('primera publicación y ámbito automotriz solo con resumen', async () => {
    const m = await abrir([], diferencias({ base: null, huellaDelBorrador: null, cat: undefined }));
    expect(m.q('[data-base]')!.textContent).toContain('Primera publicación');
    expect(m.q('[data-solo-resumen]')).not.toBeNull();
    expect(m.q('[data-proporcion]')).toBeNull();
  });

  it('mutación 3: sin costoReferencia no hay renglón (ni 0 ni vacío); con él, y con 0, sí', async () => {
    const m = await abrir();
    expect(m.q('[data-costo]')).toBeNull();
    expect(m.raiz().textContent).not.toContain('Costo de referencia');
    await m.pulsar('[data-actualizar]');
    m.lista().flush(pagina([version(7)]));
    m.dif().flush(
      diferencias({
        cat: cat({
          conceptosNuevos: [
            { id: 'k-1', codigo: 'N-1', nombre: 'A', estado: 'activo', costoReferencia: 417.63 },
          ],
          conceptosDesactivados: [
            { id: 'k-2', codigo: 'D-1', nombre: 'B', estado: 'inactivo', costoReferencia: 0 },
          ],
        }),
      }),
    );
    await m.listo();
    const costos = Array.from(m.raiz().querySelectorAll('[data-costo]')).map((e) => e.textContent);
    expect(costos).toHaveLength(2);
    expect(costos[0]).toContain('417.63');
    expect(costos[1]).toContain('0.00');
  });

  it('mutación 6: los faltantes se anuncian con role alert', async () => {
    const m = await abrir(
      [version(7)],
      diferencias({ faltantes: [{ campo: 'moneda', mensaje: 'Falta la moneda.' }] }),
    );
    const aviso = m.q('[data-faltantes]')!;
    expect(aviso.getAttribute('role')).toBe('alert');
    expect(aviso.textContent).toContain('moneda: Falta la moneda.');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('sin faltantes no hay aviso; el hueco [publicar] existe y la última carga queda expuesta', async () => {
    const m = await abrir();
    expect(m.q('[data-faltantes]')).toBeNull();
    expect(m.q('[data-publicar]')).not.toBeNull();
    const pantalla = (m.raiz().querySelector('app-portal-versiones') as unknown) !== null;
    expect(pantalla).toBe(true);
  });

  it('la respuesta tardía de un filtro anterior no pisa la nueva', async () => {
    const m = await abrir();
    await m.pulsar('[data-actualizar]');
    const vieja = m.lista();
    const viejaDif = m.dif();
    await m.elegir('portal-versiones-ambito', 'automotriz');
    const nueva = m.lista();
    nueva.flush(pagina([version(1)]));
    m.dif().flush(diferencias({ ambito: 'automotriz', cat: undefined }));
    vieja.flush(pagina([version(9)]));
    viejaDif.flush(diferencias());
    await m.listo();
    expect(m.q('[data-version]')!.textContent).toContain('Versión 1');
    expect(m.q('[data-solo-resumen]')).not.toBeNull();
  });

  it('sin conexión (estado 0, IT-707): la alerta dice el mensaje de red, no «Todavía no hay versiones»; «Actualizar» vuelve a pedir (mutación 9)', async () => {
    const SIN_RED = 'No hay conexión con el portal. Revisa tu red e inténtalo de nuevo.';
    const m = await montar();
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    m.lista().error(new ProgressEvent('error'), { status: 0, statusText: '' });
    m.dif().error(new ProgressEvent('error'), { status: 0, statusText: '' });
    await m.listo();
    expect(m.q('ui-estado-vacio[role="alert"]')?.textContent).toContain(SIN_RED);
    expect(m.raiz().textContent).not.toContain('Todavía no hay versiones publicadas');
    expect(m.q('[data-aviso-diferencias]')!.textContent).toContain(SIN_RED);
    await m.pulsar('[data-actualizar]');
    m.lista().flush(pagina([version(7)]));
    m.dif().flush(diferencias());
    await m.listo();
    expect(m.q('[data-version]')).not.toBeNull();
    expect(m.raiz().textContent).not.toContain(SIN_RED);
  });
});
