import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, isSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { RELOJ_DEL_PORTAL, SesionDelPortal } from '../sesion-del-portal';
import type { AvisoDeCodigoPc } from './dialogo-codigo-pc';
import { DialogoAltaPc } from './dialogo-alta-pc';

const P = '/api/v1/portal';
const ALTA = `${P}/sucursales/suc-1/pcs`;
const ESTADO = `${P}/sucursales/estado`;
const INICIO = Date.parse('2026-12-15T16:00:00Z');
const CODIGO = 'ALTA-FICTICIA-4821';

/** HH:MM local, calculado aquí con literales propios (L4). */
const hhmm = (ms: number) =>
  new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false }).format(
    new Date(ms),
  );

const emitido = (venceEnMs = INICIO + 15 * 60_000, codigo = CODIGO) => ({
  dispositivoId: 'pc-ficticia-9',
  codigo,
  venceEn: new Date(venceEnMs).toISOString(),
  orden: {
    id: 'o-alta-1',
    sucursalId: 'suc-1',
    tipo: 'altaPc',
    estado: 'pendiente',
    venceEn: new Date(venceEnMs).toISOString(),
  },
});

@Component({
  imports: [DialogoAltaPc],
  template: `<app-portal-dialogo-alta-pc sucursalId="suc-1" (hecho)="avisos.push($event)" />`,
})
class Anfitrion {
  readonly avisos: AvisoDeCodigoPc[] = [];
}

async function montar() {
  const reloj = { ahora: INICIO };
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      { provide: RELOJ_DEL_PORTAL, useValue: () => reloj.ahora },
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  const fixture = TestBed.createComponent(Anfitrion);
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
    }
    await fixture.whenStable();
  };
  await listo();
  const q = <T extends HTMLElement = HTMLElement>(s: string) => raiz().querySelector<T>(s);
  const abrir = async (estado: string | null = 'alDia') => {
    q('[data-alta-pc]')!.click();
    await listo();
    const req = ctl.expectOne(ESTADO);
    if (estado === null)
      req.flush(
        { codigo: 'core.permiso.denegado', mensaje: 'x' },
        { status: 403, statusText: 'x' },
      );
    else req.flush({ elementos: [{ sucursalId: 'suc-1', estado }] });
    await listo();
  };
  const llenar = (nombre: string, tipo: string) => {
    const i = q<HTMLInputElement>('[data-nombre]')!;
    i.value = nombre;
    i.dispatchEvent(new Event('input'));
    const s = q<HTMLSelectElement>('[data-tipo]')!;
    s.value = tipo;
    s.dispatchEvent(new Event('change'));
  };
  const enviar = async () => {
    q('[data-dialogo-alta] form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await listo();
  };
  const tecla = async (sel: string, key: string) => {
    q(sel)!.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
    await listo();
  };
  const alta = () => fixture.debugElement.children[0]!.componentInstance as DialogoAltaPc;
  return { fixture, ctl, sesion, reloj, raiz, listo, q, abrir, llenar, enviar, tecla, alta };
}

/** Todo lo que guarda el componente del formulario (sus campos y señales), como texto. */
function memoriaDe(objeto: object): string {
  return Object.values(objeto)
    .map((v) => (isSignal(v) ? v() : typeof v === 'function' ? null : v))
    .map((v) => {
      try {
        return JSON.stringify(v) ?? '';
      } catch {
        return '';
      }
    })
    .join('|');
}

describe('Portal: alta de PC y diálogo del código (IT-697; SPEC-SYN-003 §6 y §8.3)', () => {
  afterEach(() => localStorage.clear());

  it('cuerpo exacto con clave; código una vez, solo en el diálogo; Esc lo borra y no vuelve (mutaciones 1, 2, 6 y 8)', async () => {
    const consola = [
      vi.spyOn(console, 'log'),
      vi.spyOn(console, 'info'),
      vi.spyOn(console, 'warn'),
      vi.spyOn(console, 'error'),
      vi.spyOn(console, 'debug'),
    ];
    const m = await montar();
    await m.abrir('alDia');
    expect(m.q('[data-aviso-sin-conexion]')).toBeNull();
    expect(document.activeElement).toBe(m.q('[data-nombre]'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    await m.enviar();
    m.ctl.expectNone(ALTA);
    expect(m.q('[data-error-nombre]')?.textContent).toContain('de 1 a 100 caracteres');
    expect(m.q('[data-error-tipo]')?.textContent).toContain('Elige el tipo de la PC.');

    m.llenar('  Caja tres  ', 'caja');
    await m.enviar();
    const req = m.ctl.expectOne({ method: 'POST', url: ALTA });
    expect(req.request.body).toEqual({ nombre: 'Caja tres', tipo: 'caja' });
    expect(req.request.headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/);
    req.flush(emitido(), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.ctl.expectOne(ESTADO).flush({ elementos: [{ sucursalId: 'suc-1', estado: 'alDia' }] });
    await m.listo();

    expect(m.q('[data-dialogo-alta]')).toBeNull();
    expect(m.q('[data-codigo]')?.textContent?.trim()).toBe(CODIGO);
    expect(m.q('[data-una-vez]')?.textContent).toContain('una sola vez');
    expect(m.q('[data-cuenta]')?.textContent).toContain('15:00');
    expect(m.q('[data-estado-sucursal]')?.textContent).toContain('Al día');
    expect(m.raiz().textContent).not.toMatch(/PC creada/i);
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    // Mutación 1: el código no se guarda fuera de la señal del diálogo del código.
    expect(memoriaDe(m.alta())).not.toContain(CODIGO);
    expect(JSON.stringify({ ...localStorage })).not.toContain(CODIGO);
    expect(JSON.stringify({ ...sessionStorage })).not.toContain(CODIGO);
    expect(location.href).not.toContain(CODIGO);

    await m.tecla('[data-dialogo-codigo]', 'Escape');
    expect(m.q('[data-codigo]')).toBeNull();
    expect(m.raiz().textContent).not.toContain(CODIGO);
    expect(m.fixture.componentInstance.avisos).toEqual([
      {
        tono: 'advertencia',
        texto:
          'Se generó el código de la PC Caja tres. La PC queda por crear hasta que la sucursal se conecte y se active con el código.',
      },
    ]);
    expect(document.activeElement).toBe(m.q('[data-alta-pc]'));
    // Sin botón para volver a verlo: al reabrir solo hay un formulario vacío.
    expect(
      Array.from(m.raiz().querySelectorAll('button')).map((b) => b.textContent?.trim()),
    ).toEqual(['Alta de PC']);
    await m.abrir('alDia');
    expect(m.raiz().textContent).not.toContain(CODIGO);
    expect(m.q<HTMLInputElement>('[data-nombre]')!.value).toBe('');
    for (const espia of consola)
      for (const llamada of espia.mock.calls) expect(JSON.stringify(llamada)).not.toContain(CODIGO);
    consola.forEach((e) => e.mockRestore());
  });

  it('sin conexión: aviso con la hora ANTES de generar; no se genera mientras se consulta (mutación 4)', async () => {
    const m = await montar();
    m.q('[data-alta-pc]')!.click();
    await m.listo();
    m.llenar('Caja tres', 'caja');
    await m.enviar();
    m.ctl.expectNone(ALTA);
    expect(m.q('[data-consultando]')).not.toBeNull();
    m.reloj.ahora = INICIO + 60_000;
    m.ctl.expectOne(ESTADO).flush({ elementos: [{ sucursalId: 'suc-1', estado: 'sinConexion' }] });
    await m.listo();
    expect(m.q('[data-aviso-sin-conexion]')?.textContent?.trim()).toBe(
      `La sucursal está sin conexión: el código vence a las ${hhmm(INICIO + 16 * 60_000)}; si la sucursal no se conecta antes, habrá que generar otro.`,
    );
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    // O5: se permite generar con el aviso.
    await m.enviar();
    m.ctl.expectOne(ALTA).flush(emitido(), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.ctl.expectOne(ESTADO).flush({ elementos: [{ sucursalId: 'suc-1', estado: 'sinConexion' }] });
    await m.listo();
    expect(m.q('[data-estado-sucursal]')?.textContent).toContain('Sin conexión');
  });

  it('estado desconocido (403): también avisa antes de generar', async () => {
    const m = await montar();
    await m.abrir(null);
    expect(m.q('[data-aviso-sin-conexion]')?.textContent).toContain(
      'No se pudo saber si la sucursal está conectada',
    );
    expect(m.q('[data-aviso-sin-conexion]')?.textContent).toContain(
      `vence a las ${hhmm(INICIO + 15 * 60_000)}`,
    );
  });

  it('segundo factor cancelado: su mensaje; al repetir, la MISMA clave; otra apertura, otra clave (mutación 3)', async () => {
    const m = await montar();
    await m.abrir();
    m.llenar('Caja tres', 'caja');
    await m.enviar();
    const primera = m.ctl.expectOne(ALTA);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await m.listo();
    m.sesion.cancelarConfirmacion();
    await m.listo();
    m.ctl.expectNone(ALTA);
    expect(m.q('[data-error-alta]')?.textContent?.trim()).toBe(
      'No se generó el código: no se repitió el segundo factor.',
    );
    expect(m.q('[data-codigo]')).toBeNull();

    await m.enviar();
    const segunda = m.ctl.expectOne(ALTA);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    segunda.flush(
      { codigo: 'syn.dispositivo.tipo_no_valido', mensaje: 'x' },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    expect(m.q('[data-error-tipo]')?.textContent).toContain('Elige un tipo de PC de la lista.');
    expect(document.activeElement).toBe(m.q('[data-tipo]'));

    await m.tecla('[data-dialogo-alta]', 'Escape');
    expect(m.q('[data-dialogo-alta]')).toBeNull();
    await m.abrir();
    m.llenar('Caja tres', 'caja');
    await m.enviar();
    const nueva = m.ctl.expectOne(ALTA);
    expect(nueva.request.headers.get('Idempotency-Key')).not.toBe(clave);
    nueva.flush(
      { codigo: 'syn.dispositivo.nombre_repetido', mensaje: 'x' },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    expect(m.q('[data-error-nombre]')?.textContent).toContain('Ya hay una PC con ese nombre');
  });

  it('409 alta repetida: aviso sin código y «Generar otro código» con el dispositivoId (mutación 5)', async () => {
    const m = await montar();
    await m.abrir();
    m.llenar('Caja tres', 'caja');
    await m.enviar();
    m.ctl
      .expectOne(ALTA)
      .flush(
        { codigo: 'syn.pc.alta_repetida', mensaje: 'x', dispositivoId: 'pc-ficticia-9' },
        { status: 409, statusText: 'Conflict' },
      );
    await m.listo();
    expect(m.q('[data-error-alta]')?.textContent).toContain('no se puede volver a mostrar');
    expect(m.q('[data-codigo]')).toBeNull();
    expect(m.q('[data-generar]')).toBeNull();
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    m.q('[data-otro-codigo]')!.click();
    await m.listo();
    const otro = m.ctl.expectOne({ method: 'POST', url: `${P}/pcs/pc-ficticia-9/codigo` });
    expect(otro.request.body).toEqual({});
    otro.flush(emitido(INICIO + 15 * 60_000, 'OTRO-FICTICIO-5'), {
      status: 202,
      statusText: 'Accepted',
    });
    await m.listo();
    m.ctl.expectOne(ESTADO).flush({ elementos: [] });
    await m.listo();
    expect(m.q('[data-dialogo-alta]')).toBeNull();
    expect(m.q('[data-codigo]')?.textContent?.trim()).toBe('OTRO-FICTICIO-5');
    expect(m.q('[data-estado-sucursal]')?.textContent).toContain('sin dato');
  });

  it('cuenta atrás contra `venceEn` del servidor y aviso al vencer (mutación 7)', async () => {
    const m = await montar();
    await m.abrir();
    m.llenar('Caja tres', 'caja');
    await m.enviar();
    m.ctl.expectOne(ALTA).flush(emitido(INICIO + 65_000), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.ctl.expectOne(ESTADO).flush({ elementos: [] });
    await m.listo();
    expect(m.q('[data-cuenta]')?.textContent).toContain('1:05');
    expect(m.q('[data-cuenta]')?.textContent).toContain(hhmm(INICIO + 65_000));
    m.reloj.ahora = INICIO + 66_000;
    await new Promise((r) => setTimeout(r, 1100));
    await m.listo();
    expect(m.q('[data-cuenta]')).toBeNull();
    expect(m.q('[data-vencido]')?.textContent).toContain(
      'El código ya venció. Genera otro código.',
    );
    m.q('[data-cerrar]')!.click();
    await m.listo();
    expect(m.q('[data-codigo]')).toBeNull();
  });

  it('red caída: no se sabe si se generó; la misma clave al repetir', async () => {
    const m = await montar();
    await m.abrir();
    m.llenar('Caja tres', 'caja');
    await m.enviar();
    const r = m.ctl.expectOne(ALTA);
    const clave = r.request.headers.get('Idempotency-Key');
    r.error(new ProgressEvent('error'));
    await m.listo();
    expect(m.q('[data-error-alta]')?.textContent).toContain('No hay conexión con el portal.');
    await m.enviar();
    expect(m.ctl.expectOne(ALTA).request.headers.get('Idempotency-Key')).toBe(clave);
  });

  it('M8 (IT-697): Escape deja la señal del código en null y el código no vuelve al reabrir (mutación 8)', async () => {
    const m = await montar();
    await m.abrir('alDia');
    m.llenar('Caja tres', 'caja');
    await m.enviar();
    m.ctl
      .expectOne({ method: 'POST', url: ALTA })
      .flush(emitido(), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.ctl.expectOne(ESTADO).flush({ elementos: [{ sucursalId: 'suc-1', estado: 'alDia' }] });
    await m.listo();
    const codigo = m.alta()['dialogoCodigo']();
    expect(codigo['vista']()).not.toBeNull();
    await m.tecla('[data-dialogo-codigo]', 'Escape');
    expect(codigo['vista']()).toBeNull();
    expect(m.q('[data-codigo]')).toBeNull();
    await m.abrir('alDia');
    expect(codigo['vista']()).toBeNull();
    expect(m.raiz().textContent).not.toContain(CODIGO);
  });
});
