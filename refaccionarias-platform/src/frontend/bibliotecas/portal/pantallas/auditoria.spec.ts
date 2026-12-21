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
const AUD = `${P}/auditoria`;
const USUARIO = '0a1b2c3d-0000-4000-8000-000000000001';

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

const entrada = (id: string, mas: object = {}) => ({
  id,
  creadoEn: '2026-12-14T16:00:00Z',
  usuario: { id: USUARIO, nombre: 'Persona Ficticia' },
  dispositivoId: null,
  sucursalId: 's-1',
  entidad: 'concepto',
  entidadId: 'k-1',
  accion: 'actualizar',
  valoresAnteriores: { nombre: 'Antes ficticio' },
  valoresNuevos: { nombre: 'Después ficticio' },
  autorizacionId: null,
  correlacion: null,
  ...mas,
});

const pagina = (datos: object[], total = datos.length, p = 1) => ({
  datos,
  pagina: p,
  tamano: 50,
  total,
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
  const harness = await RouterTestingHarness.create('/portal/auditoria');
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
  const escribir = async (id: string, valor: string) => {
    const e = q<HTMLInputElement>(`#${id}`)!;
    e.value = valor;
    e.dispatchEvent(new Event('input'));
    await listo();
  };
  const pulsar = async (sel: string) => {
    q(sel)!.click();
    await listo();
  };
  const consultar = async () => {
    q('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await listo();
  };
  const aud = () => ctl.match((p) => p.url.startsWith(AUD));
  const foco = () => raiz().ownerDocument.activeElement;
  return { ctl, raiz, listo, q, escribir, pulsar, consultar, aud, foco };
}

/** Una empresa: el servidor la toma, así que la primera consulta sale sola. */
async function abrir(datos: object[] = [entrada('a-1')], total?: number) {
  const m = await montar();
  m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [empresa('e-1')] });
  await m.listo();
  m.ctl.expectOne(`${P}/sucursales`).flush({
    elementos: [{ id: 's-1', empresaId: 'e-1', codigo: 'N', nombre: 'Norte Ficticia' }],
  });
  await m.listo();
  const [primera] = m.aud();
  primera.flush(pagina(datos, total));
  await m.listo();
  return m;
}

describe('Portal: pantalla de auditoría (IT-742; SPEC-SYN-003 §6)', () => {
  it('lista: fecha, usuario, sucursal, entidad y acción; menú; axe; sin filtros vacíos en la URL', async () => {
    const m = await abrir();
    const fila = m.q('[data-entrada]')!;
    for (const t of ['Persona Ficticia', 'Norte Ficticia', 'concepto', 'actualizar', '14/12/26'])
      expect(fila.textContent).toContain(t);
    expect(m.q('a[href="/portal/auditoria"]')).not.toBeNull();
    expect(m.raiz().textContent).toContain('Fecha y hora (hora de este equipo)');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.ctl.verify();
  });

  it('AC-2: rango de 32 días y hasta anterior a desde se marcan en el campo y no llaman', async () => {
    const m = await abrir();
    await m.escribir('aud-desde', '2026-11-01');
    await m.escribir('aud-hasta', '2026-12-02');
    await m.consultar();
    expect(m.q('#aud-hasta-error')?.textContent).toContain('31 días');
    expect(m.q('#aud-hasta')?.getAttribute('aria-invalid')).toBe('true');
    expect(m.aud().length).toBe(0);
    await m.escribir('aud-hasta', '2026-10-31');
    await m.consultar();
    expect(m.q('#aud-hasta-error')?.textContent).toContain('anterior');
    expect(m.aud().length).toBe(0);
    await m.escribir('aud-hasta', '2026-12-01');
    await m.consultar();
    expect(m.aud().length).toBe(1);
  });

  it('AC-3: un usuario que no es GUID da error en el campo, sin petición, y el foco va a él', async () => {
    const m = await abrir();
    await m.escribir('aud-usuarioId', 'no-es-guid');
    await m.consultar();
    await m.listo();
    expect(m.q('#aud-usuarioId-error')?.textContent).toContain('no es válido');
    expect(m.aud().length).toBe(0);
    expect(m.foco()?.id).toBe('aud-usuarioId');
    await m.escribir('aud-usuarioId', USUARIO);
    await m.consultar();
    const [c] = m.aud();
    expect(c.request.url).toContain(`usuarioId=${USUARIO}`);
  });

  it('AC-4: 403 dice sin permiso y no hay tabla', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [empresa('e-1')] });
    await m.listo();
    m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [] });
    await m.listo();
    m.aud()[0].flush(
      { codigo: 'core.permiso.denegado', mensaje: 'x' },
      { status: 403, statusText: 'Forbidden' },
    );
    await m.listo();
    expect(m.q('[data-error-seccion]')?.textContent).toContain(
      'No tiene permiso para consultar la auditoría',
    );
    expect(m.q('table')).toBeNull();
  });

  it('AC-4: 404 dice que la empresa o sucursal no existe', async () => {
    const m = await abrir();
    await m.consultar();
    m.aud()[0].flush(
      { codigo: 'core.no_existe', mensaje: 'x' },
      { status: 404, statusText: 'Not Found' },
    );
    await m.listo();
    expect(m.q('[data-error-seccion]')?.textContent).toContain('La empresa o sucursal no existe');
  });

  it('AC-4: 422 pone el mensaje junto a cada campo y lleva el foco al primero', async () => {
    const m = await abrir();
    await m.consultar();
    m.aud()[0].flush(
      {
        codigo: 'core.datos_invalidos',
        mensaje: 'x',
        detalle: [
          { campo: 'hasta', mensaje: 'Mensaje ficticio de hasta.' },
          { campo: 'desde', mensaje: 'Mensaje ficticio de desde.' },
        ],
      },
      { status: 422, statusText: 'Unprocessable' },
    );
    await m.listo();
    expect(m.q('#aud-desde-error')?.textContent).toContain('de desde');
    expect(m.q('#aud-hasta-error')?.textContent).toContain('de hasta');
    expect(m.foco()?.id).toBe('aud-desde');
  });

  it('AC-5: "[oculto]" se dice «Oculto (sin permiso)»', async () => {
    const m = await abrir([
      entrada('a-1', { valoresAnteriores: { costo: '[oculto]', nombre: 'Visible' } }),
    ]);
    await m.pulsar('[data-detalle]');
    const texto = m.q('[data-anteriores]')!.textContent!;
    expect(texto).toContain('costo: Oculto (sin permiso)');
    expect(texto).toContain('nombre: Visible');
    expect(texto).not.toContain('[oculto]');
  });

  it('AC-5: un valor con HTML se pinta como texto y no crea elementos', async () => {
    const m = await abrir([
      entrada('a-1', { valoresNuevos: { nombre: '<img src=x onerror=alert(1)>' } }),
    ]);
    await m.pulsar('[data-detalle]');
    expect(m.q('[data-nuevos]')!.textContent).toContain('<img src=x onerror=alert(1)>');
    expect(m.raiz().querySelector('img')).toBeNull();
  });

  it('AC-6: paginación de 50; «Siguiente» queda deshabilitado en la última página según total', async () => {
    const m = await abrir([entrada('a-1')], 120);
    expect(m.q('[data-conteo]')?.textContent).toContain('1 de 3');
    expect(m.q('[data-siguiente]')?.getAttribute('aria-disabled')).toBe('false');
    expect(m.q('[data-anterior]')?.getAttribute('aria-disabled')).toBe('true');
    await m.pulsar('[data-siguiente]');
    let [c] = m.aud();
    expect(c.request.url).toContain('pagina=2&tamano=50');
    c.flush(pagina([entrada('a-2')], 120, 2));
    await m.listo();
    await m.pulsar('[data-siguiente]');
    [c] = m.aud();
    expect(c.request.url).toContain('pagina=3&tamano=50');
    c.flush(pagina([entrada('a-3')], 120, 3));
    await m.listo();
    expect(m.q('[data-siguiente]')?.getAttribute('aria-disabled')).toBe('true');
    await m.pulsar('[data-siguiente]');
    expect(m.aud().length).toBe(0);
  });

  it('AC-7: filtros, «Consultar», detalle por fila y paginación son botones o campos nativos; Esc cierra y devuelve el foco', async () => {
    const m = await abrir();
    const q = m.raiz().querySelectorAll('input, select, button');
    expect(q.length).toBeGreaterThan(8);
    expect(
      m.raiz().querySelector('[tabindex]:not([tabindex="-1"]):not([tabindex="0"])'),
    ).toBeNull();
    await m.pulsar('[data-detalle]');
    expect(m.foco()?.getAttribute('data-titulo-panel')).not.toBeNull();
    m.q('[data-panel]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await m.listo();
    expect(m.q('[data-panel]')).toBeNull();
    expect(m.foco()?.hasAttribute('data-detalle')).toBe(true);
  });

  it('con varias empresas no consulta hasta elegir una; luego manda empresaId y sucursales de ella', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [empresa('e-1'), empresa('e-2')] });
    await m.listo();
    expect(m.aud().length).toBe(0);
    const s = m.q<HTMLSelectElement>('#aud-empresaId')!;
    s.value = 'e-2';
    s.dispatchEvent(new Event('change'));
    await m.listo();
    m.ctl.expectOne(`${P}/sucursales?empresaId=e-2`).flush({ elementos: [] });
    await m.listo();
    await m.consultar();
    expect(m.aud()[0].request.url).toContain('empresaId=e-2');
  });
});
