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
const LISTA = `${P}/invitaciones?pagina=1&tamano=25`;

const fila = (id: string, correo: string, estado: string) => ({
  id,
  correo,
  tipo: 'administrador',
  estado,
  venceEn: '2026-12-30T16:00:00Z',
  invitadoPor: 'Ana',
  usadaEn: null,
  creadoEn: '2026-12-20T16:00:00Z',
});
const PAGINA = {
  datos: [
    fila('i-1', 'pendiente@ejemplo.test', 'pendiente'),
    fila('i-2', 'usada@ejemplo.test', 'usada'),
    fila('i-3', 'vencida@ejemplo.test', 'vencida'),
  ],
  pagina: 1,
  tamano: 25,
  total: 3,
};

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
  const harness = await RouterTestingHarness.create('/portal/invitaciones');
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
  const botones = (texto: string) =>
    Array.from(raiz().querySelectorAll('button')).filter((b) => b.textContent?.trim() === texto);
  return { harness, ctl, raiz, listo, botones };
}

describe('Portal: invitaciones (IT-915; SPEC-SYN-003 §6; contrato IT-804)', () => {
  it('AC-1: la lista pide solo GET, muestra columnas y nunca código; solo las pendientes se cancelan (M4)', async () => {
    const m = await montar();
    m.ctl.expectOne({ method: 'GET', url: LISTA }).flush(PAGINA);
    await m.listo();
    const filas = Array.from(m.raiz().querySelectorAll('[data-invitacion]'));
    expect(filas).toHaveLength(3);
    const columnas = Array.from(m.raiz().querySelectorAll('th')).map((t) => t.textContent?.trim());
    expect(columnas).toEqual(['Correo', 'Tipo', 'Estado', 'Vence', 'Invitó', 'Acción']);
    expect(m.raiz().querySelector('section')!.textContent).not.toMatch(/c[óo]digo/i);
    const botones = Array.from(m.raiz().querySelectorAll<HTMLButtonElement>('[data-cancelar]'));
    expect(botones.map((b) => b.disabled)).toEqual([false, true, true]);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('AC-2: cancelar sin confirmar no llama al servidor (M3); confirmar manda DELETE y relee', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(PAGINA);
    await m.listo();
    m.raiz().querySelector<HTMLButtonElement>('[data-cancelar]')!.click();
    await m.listo();
    m.ctl.expectNone(`${P}/invitaciones/i-1`);
    expect(m.raiz().querySelector('[data-confirmar-cancelar]')).not.toBeNull();
    expect(document.activeElement?.hasAttribute('data-no-cancelar')).toBe(true);
    m.botones('No cancelar')[0]!.click();
    await m.listo();
    m.ctl.expectNone(`${P}/invitaciones/i-1`);
    expect(m.raiz().querySelector('[data-confirmar-cancelar]')).toBeNull();

    m.raiz().querySelector<HTMLButtonElement>('[data-cancelar]')!.click();
    await m.listo();
    m.botones('Sí, cancelar')[0]!.click();
    await m.listo();
    const r = m.ctl.expectOne({ method: 'DELETE', url: `${P}/invitaciones/i-1` });
    expect(r.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    r.flush(null, { status: 204, statusText: 'No Content' });
    await m.listo();
    m.ctl
      .expectOne(LISTA)
      .flush({ ...PAGINA, datos: [fila('i-1', 'pendiente@ejemplo.test', 'vencida')] });
    await m.listo();
    expect(m.raiz().querySelector('[data-aviso]')?.textContent).toContain('Se canceló');
    expect(m.raiz().querySelector<HTMLButtonElement>('[data-cancelar]')!.disabled).toBe(true);
  });

  it('AC-3: 409 usada dice su mensaje y relee la lista', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(PAGINA);
    await m.listo();
    m.raiz().querySelector<HTMLButtonElement>('[data-cancelar]')!.click();
    await m.listo();
    m.botones('Sí, cancelar')[0]!.click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/invitaciones/i-1`)
      .flush({ codigo: 'portal.invitacion.usada', mensaje: 'x' }, { status: 409, statusText: 'x' });
    await m.listo();
    expect(m.raiz().querySelector('[data-aviso]')?.textContent).toContain('ya se usó');
    m.ctl
      .expectOne(LISTA)
      .flush({ ...PAGINA, datos: [fila('i-1', 'pendiente@ejemplo.test', 'usada')] });
  });

  it('AC-4: 403 portal.sesion.confirmar con el segundo factor cancelado no es error genérico (M6)', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(PAGINA);
    await m.listo();
    m.raiz().querySelector<HTMLButtonElement>('[data-cancelar]')!.click();
    await m.listo();
    m.botones('Sí, cancelar')[0]!.click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/invitaciones/i-1`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await m.listo();
    // El interceptor abre la confirmación del segundo factor; al cancelarla llega el error.
    m.botones('Cancelar')
      .find((b) => !b.hasAttribute('data-cancelar'))
      ?.click();
    await m.listo();
    m.ctl.expectNone(`${P}/invitaciones/i-1`);
    expect(m.raiz().querySelector('[data-aviso]')?.textContent).toContain(
      'no se repitió el segundo factor',
    );
  });

  it('AC-5: filtrar por estado y paginar piden las rutas del contrato', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush({ ...PAGINA, total: 60 });
    await m.listo();
    m.raiz().querySelector<HTMLButtonElement>('[data-siguiente]')!.click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/invitaciones?pagina=2&tamano=25`)
      .flush({ ...PAGINA, pagina: 2, total: 60 });
    await m.listo();
    const sel = m.raiz().querySelector<HTMLSelectElement>('select')!;
    sel.value = 'pendiente';
    sel.dispatchEvent(new Event('change'));
    await m.listo();
    m.ctl.expectOne(`${P}/invitaciones?estado=pendiente&pagina=1&tamano=25`).flush(PAGINA);
  });

  it('AC-6: 403 al listar se dice en la sección, nunca lista vacía', async () => {
    const m = await montar();
    m.ctl
      .expectOne(LISTA)
      .flush({ codigo: 'core.permiso.denegado', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    expect(m.raiz().textContent).toContain('No tienes permiso');
    expect(m.raiz().querySelector('[data-invitacion]')).toBeNull();
  });
});
