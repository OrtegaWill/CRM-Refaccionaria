import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';
const EXI = `${P}/existencias`;

const empresa = (id: string) => ({
  id,
  organizacionId: 'o',
  razonSocial: 'Empresa ' + id,
  identificadorFiscal: 'X',
  moneda: 'MXN',
  zonaHoraria: 'z',
  preciosConImpuesto: false,
  activo: true,
  version: 1,
});

const concepto = (id: string, sucursales: object[]) => ({
  conceptoId: id,
  codigo: 'COD-' + id,
  nombre: 'Concepto ficticio ' + id,
  sucursales,
});

const pagina = (datos: object[], total = datos.length) => ({ datos, pagina: 1, tamano: 50, total });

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
  const harness = await RouterTestingHarness.create('/portal/existencias');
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
  const q = <T extends HTMLElement>(sel: string) => raiz().querySelector<T>(sel);
  const escribir = async (valor: string) => {
    const e = q<HTMLInputElement>('#ex-q')!;
    e.value = valor;
    e.dispatchEvent(new Event('input'));
    await listo();
  };
  const buscar = async () => {
    q('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await listo();
  };
  const pedidos = (texto: string) =>
    ctl.match((p) => p.url.startsWith(EXI) && p.url.includes(texto));
  const foco = () => raiz().ownerDocument.activeElement;
  return { ctl, raiz, listo, q, escribir, buscar, pedidos, foco };
}

/** Una empresa: el servidor la toma, así que solo hay que buscar. */
async function abrir() {
  const m = await montar();
  m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [empresa('e-1')] });
  await m.listo();
  m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [] });
  await m.listo();
  return m;
}

describe('Portal: pantalla de existencia en red (IT-744; SPEC-SYN-003 §6 y §7.4)', () => {
  it('IT744_4: un carácter no hace petición y marca el campo', async () => {
    const m = await abrir();
    await m.escribir('a');
    await m.buscar();
    expect(m.pedidos('q=')).toEqual([]);
    expect(m.q('#ex-q')!.getAttribute('aria-invalid')).toBe('true');
    expect(m.q('#ex-q-error')!.textContent).toContain('al menos 2 caracteres');
    expect(m.raiz().querySelector('[data-concepto]')).toBeNull();
    const axe = await violacionesAxe(m.raiz());
    expect(axe).toEqual([]);
  });

  it('IT744_5: número si hay cantidad; «Hay» o «No hay» si no; ausente es «Sin dato», no cero', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'))
      .flush(
        pagina([
          concepto('c-1', [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: 5,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
            {
              sucursalId: 's-2',
              nombre: 'Sur',
              disponible: null,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
          ]),
          concepto('c-2', [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: null,
              hayExistencia: false,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
          ]),
        ]),
      );
    await m.listo();
    // Solo el texto directo de la celda (sin la fecha de `<small>`).
    const celdas = Array.from(m.raiz().querySelectorAll<HTMLElement>('[data-celda]')).map((c) =>
      Array.from(c.childNodes)
        .filter((n) => n.nodeType === Node.TEXT_NODE)
        .map((n) => n.textContent)
        .join('')
        .trim(),
    );
    // c-1: Norte 5, Sur Hay; c-2: Norte No hay, Sur Sin dato (columna Sur existe por c-1).
    expect(celdas).toEqual(['5', 'Hay', 'No hay', 'Sin dato']);
    expect(m.q('[data-concepto][data-id="c-2"] [data-sucursal="s-2"]')!.textContent).toContain(
      'Sin dato',
    );
  });

  it('IT744_6: cada celda muestra su fecha y el encabezado dice la zona de este equipo', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI))
      .flush(
        pagina([
          concepto('c-1', [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: 2,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
          ]),
        ]),
      );
    await m.listo();
    expect(m.q('caption')!.textContent).toContain('hora de este equipo');
    const fechas = m.q('[data-celda] small')!.textContent!.trim();
    expect(fechas.length).toBeGreaterThan(0);
    expect(fechas).toMatch(/\d/);
  });

  it('IT744_7: una respuesta tardía de la búsqueda anterior no reemplaza la nueva', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    await m.escribir('cd');
    await m.buscar();
    const nueva = m.ctl.expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=cd'));
    const vieja = m.ctl.expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'));
    nueva.flush(pagina([concepto('nuevo', [])]));
    await m.listo();
    vieja.flush(pagina([concepto('viejo', [])]));
    await m.listo();
    expect(m.q('[data-concepto][data-id="nuevo"]')).not.toBeNull();
    expect(m.q('[data-concepto][data-id="viejo"]')).toBeNull();
  });

  it('IT744_8: 403 y 404 se dicen por su código, con el mensaje de la pantalla; el error de red ofrece Reintentar', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI))
      .flush({ codigo: 'core.permiso.denegado', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    expect(m.raiz().textContent).toContain('No tienes permiso para consultar existencias');
    expect(m.q('[data-reintentar]')).toBeNull();
    await m.buscar();
    m.ctl.expectOne((p) => p.url.startsWith(EXI)).error(new ProgressEvent('error'));
    await m.listo();
    expect(m.q('[data-reintentar]')).not.toBeNull();
  });

  it('IT744_9: Esc limpia el filtro; la ruta y el enlace del marco están; axe sin violaciones con resultados', async () => {
    const m = await abrir();
    expect(m.q('a[href$="/existencias"]')).not.toBeNull();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI))
      .flush(
        pagina([
          concepto('c-1', [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: 1,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
          ]),
        ]),
      );
    await m.listo();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.q('#ex-q')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await m.listo();
    expect(m.q<HTMLInputElement>('#ex-q')!.value).toBe('');
    expect(m.raiz().querySelector('[data-concepto]')).toBeNull();
  });
});

/** IT-767: frescura de cada sucursal (SPEC-SYN-003 §6 y §7.5; contrato de IT-761). Literales propios (L4). */
describe('Portal: frescura de las sucursales en existencia en red (IT-767; SPEC-SYN-003 §6 y §7.5)', () => {
  const textosDeFrescura = (m: Awaited<ReturnType<typeof abrir>>) =>
    Array.from(m.raiz().querySelectorAll<HTMLElement>('[data-frescura] li')).map((li) =>
      li.textContent!.replace(/\s+/g, ' ').trim(),
    );

  it('IT767_1: una lista por sucursal; «Al día» y «Atrasada» con su fecha; solo el encabezado atrasado lleva su línea', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'))
      .flush({
        ...pagina([
          concepto('c-1', [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: 5,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
            {
              sucursalId: 's-2',
              nombre: 'Sur',
              disponible: 3,
              hayExistencia: true,
              actualizadoEn: '2026-12-20T08:30:00Z',
            },
          ]),
        ]),
        frescura: [
          {
            sucursalId: 's-1',
            aplicadoHasta: 120,
            ultimaConexion: '2026-12-21T10:00:00Z',
            estado: 'alDia',
          },
          {
            sucursalId: 's-2',
            aplicadoHasta: 100,
            ultimaConexion: '2026-12-20T08:30:00Z',
            estado: 'atrasada',
          },
        ],
      });
    await m.listo();
    const textos = textosDeFrescura(m);
    expect(textos.length).toBe(2);
    expect(textos[0]).toContain('Al día');
    expect(textos[1]).toContain('Atrasada');
    expect(textos[1]).toContain(formatearFechaHora('2026-12-20T08:30:00Z'));
    const marcas = Array.from(m.raiz().querySelectorAll<HTMLElement>('thead th small'));
    expect(marcas.map((s) => s.textContent!.trim())).toEqual(['Atrasada']);
    expect(marcas[0].closest('th')!.textContent).toContain('Sur');
  });

  it('IT767_2: una sucursal sinEnlace con fechas nulas dice «Sin enlazar» y «Sin conexión registrada»; su celda dice «Sin dato», nunca cero', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'))
      .flush({
        ...pagina([
          concepto('c-1', [
            {
              sucursalId: 's-3',
              nombre: 'Oriente',
              disponible: null,
              hayExistencia: null,
              actualizadoEn: '2026-12-21T09:00:00Z',
            },
          ]),
        ]),
        frescura: [
          {
            sucursalId: 's-3',
            aplicadoHasta: null,
            ultimaConexion: null,
            estado: 'sinEnlace',
          },
        ],
      });
    await m.listo();
    const textos = textosDeFrescura(m);
    expect(textos.length).toBe(1);
    expect(textos[0]).toContain('Sin enlazar');
    expect(textos[0]).toContain('Sin conexión registrada');
    const celda = m.raiz().querySelector<HTMLElement>('[data-celda][data-sucursal="s-3"]');
    expect(celda!.textContent).toContain('Sin dato');
    expect(celda!.textContent!.trim().startsWith('0')).toBe(false);
  });

  it('IT767_3: un estado desconocido se muestra tal cual', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'))
      .flush({
        ...pagina([]),
        frescura: [
          { sucursalId: 's-4', aplicadoHasta: 5, ultimaConexion: null, estado: 'estadoNuevo' },
        ],
      });
    await m.listo();
    expect(textosDeFrescura(m)[0]).toContain('estadoNuevo');
  });

  it('IT767_4: sin frescura, o con lista vacía, no hay lista ni la palabra «undefined»', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'))
      .flush(
        pagina([
          concepto('c-1', [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: 1,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
          ]),
        ]),
      );
    await m.listo();
    expect(m.raiz().querySelector('[data-frescura]')).toBeNull();
    expect(m.raiz().textContent).not.toContain('undefined');
    expect(m.raiz().querySelector('thead th small')).toBeNull();
  });

  it('IT767_5: en la página siguiente la lista muestra solo la frescura nueva, no la acumulada', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'))
      .flush({
        ...pagina(
          [
            concepto('c-1', [
              {
                sucursalId: 's-1',
                nombre: 'Norte',
                disponible: 1,
                hayExistencia: true,
                actualizadoEn: '2026-12-21T10:00:00Z',
              },
            ]),
          ],
          120,
        ),
        frescura: [
          {
            sucursalId: 's-1',
            aplicadoHasta: 120,
            ultimaConexion: '2026-12-21T10:00:00Z',
            estado: 'alDia',
          },
        ],
      });
    await m.listo();
    expect(textosDeFrescura(m).length).toBe(1);
    m.q<HTMLElement>('[data-siguiente]')!.click();
    await m.listo();
    m.ctl
      .expectOne(
        (p) => p.url.startsWith(EXI) && p.url.includes('q=ba') && p.url.includes('pagina=2'),
      )
      .flush({
        ...pagina(
          [
            concepto('c-2', [
              {
                sucursalId: 's-2',
                nombre: 'Sur',
                disponible: 2,
                hayExistencia: true,
                actualizadoEn: '2026-12-20T08:30:00Z',
              },
            ]),
          ],
          120,
        ),
        pagina: 2,
        frescura: [
          {
            sucursalId: 's-2',
            aplicadoHasta: 100,
            ultimaConexion: '2026-12-20T08:30:00Z',
            estado: 'atrasada',
          },
        ],
      });
    await m.listo();
    const textos = textosDeFrescura(m);
    expect(textos.length).toBe(1);
    expect(textos[0]).toContain('Atrasada');
    expect(textos[0]).not.toContain('Al día');
  });

  it('IT767_6: axe sin violaciones con la lista visible, y la lista tiene nombre accesible', async () => {
    const m = await abrir();
    await m.escribir('ba');
    await m.buscar();
    m.ctl
      .expectOne((p) => p.url.startsWith(EXI) && p.url.includes('q=ba'))
      .flush({
        ...pagina([
          concepto('c-1', [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: 1,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
          ]),
        ]),
        frescura: [
          {
            sucursalId: 's-1',
            aplicadoHasta: 120,
            ultimaConexion: '2026-12-21T10:00:00Z',
            estado: 'alDia',
          },
        ],
      });
    await m.listo();
    expect(m.q('ul[data-frescura]')!.getAttribute('aria-label')).toBe(
      'Qué tan al día están los datos',
    );
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });
});
