import { Component, signal } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { HistorialPc } from './historial-pc';
import { EventoDeHistorial, textoDeEvento } from '../historial-pc.tipos';

const URL = '/api/v1/portal/pcs/';
const ev = (id: string, mas: object = {}) => ({
  id,
  ocurrio: '2026-12-15T16:00:00Z',
  clase: 'sesion',
  resultado: 'iniciada',
  motivo: null,
  usuarioId: null,
  tipoDeOrden: null,
  cuantas: null,
  hasta: null,
  ...mas,
});

@Component({
  imports: [HistorialPc],
  template: `<button id="fila">Historial</button>
    @if (abierto()) {
      <app-portal-historial-pc [pcId]="pc()" pcNombre="Caja" (cerrado)="abierto.set(false)" />
    }`,
})
class Anfitrion {
  readonly pc = signal('pc-1');
  readonly abierto = signal(true);
}

async function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  const f = TestBed.createComponent(Anfitrion);
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => f.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      f.detectChanges();
    }
    await f.whenStable();
  };
  document.body.appendChild(raiz());
  raiz().querySelector<HTMLElement>('#fila')!.focus();
  f.detectChanges();
  await listo();
  const pedir = (pc: string) => ctl.expectOne((r) => r.url === `${URL}${pc}/historial`);
  return { f, ctl, raiz, listo, pedir };
}

describe('Portal: historial de PC (IT-698; SPEC-SYN-003 §6 F3)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('línea de tiempo con textos por clase, conteo en vivo, encabezados y axe', async () => {
    const m = await montar();
    m.pedir('pc-1').flush({
      elementos: [
        ev('1', {
          clase: 'rechazo',
          resultado: null,
          motivo: 'suspendida',
          cuantas: 47,
          hasta: '2026-12-15T16:59:00Z',
        }),
        ev('2', { clase: 'sesion', resultado: 'rechazada', motivo: 'suspendida' }),
        ev('3', {
          clase: 'orden',
          resultado: 'ejecutada',
          tipoDeOrden: 'reactivarPc',
          usuarioId: 'abcdef12-0000',
        }),
        ev('4'),
      ],
      siguiente: null,
    });
    await m.listo();
    const filas = Array.from(m.raiz().querySelectorAll('[data-evento]')).map((l) => l.textContent);
    expect(filas).toHaveLength(4);
    expect(filas[0]).toContain('47 intentos de una pc suspendida entre');
    expect(filas[1]).toContain('Sesión rechazada: PC suspendida');
    expect(filas[2]).toContain('Orden Reactivar PC: ejecutada');
    expect(filas[2]).toContain('abcdef12');
    expect(filas[3]).toContain('Inició sesión');
    expect(m.raiz().querySelector('[data-conteo]')!.getAttribute('aria-live')).toBe('polite');
    expect(m.raiz().querySelector('[data-conteo]')!.textContent).toContain('4 eventos');
    expect(m.raiz().querySelector('h2')).not.toBeNull();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 6: «Cargar más» solo con siguiente; manda el cursor tal cual y agrega al final', async () => {
    const m = await montar();
    m.pedir('pc-1').flush({ elementos: [ev('1')], siguiente: 'cur+/1' });
    await m.listo();
    const mas = m.raiz().querySelector<HTMLButtonElement>('[data-cargar-mas]')!;
    expect(mas).not.toBeNull();
    mas.click();
    const p = m.ctl.expectOne((r) => r.url === `${URL}pc-1/historial`);
    expect(p.request.params.get('antesDe')).toBe('cur+/1');
    p.flush({ elementos: [ev('2')], siguiente: null });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-evento]')).toHaveLength(2);
    expect(m.raiz().querySelector('[data-cargar-mas]')).toBeNull();
  });

  it('mutación 4: cambiar de PC descarta lo cargado y una respuesta vieja no se pinta', async () => {
    const m = await montar();
    const vieja = m.pedir('pc-1');
    m.f.componentInstance.pc.set('pc-2');
    m.f.detectChanges();
    await m.listo();
    const nueva = m.pedir('pc-2');
    nueva.flush({ elementos: [ev('nuevo')], siguiente: null });
    await m.listo();
    vieja.flush({ elementos: [ev('viejo-a'), ev('viejo-b')], siguiente: 'x' });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-evento]')).toHaveLength(1);
    expect(m.raiz().querySelector('[data-cargar-mas]')).toBeNull();
  });

  it('mutación 5: 403 y 404 se dicen; no se pintan como historial vacío', async () => {
    const m = await montar();
    m.pedir('pc-1').flush({ mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    expect(m.raiz().querySelector('[data-error-historial]')!.textContent).toContain(
      'No tienes permiso',
    );
    expect(m.raiz().querySelector('[data-sin-historial]')).toBeNull();
    m.f.componentInstance.pc.set('pc-2');
    m.f.detectChanges();
    await m.listo();
    m.pedir('pc-2').flush({ mensaje: 'x' }, { status: 404, statusText: 'x' });
    await m.listo();
    expect(m.raiz().querySelector('[data-error-historial]')!.textContent).toContain(
      'Ya no existe o no está a su alcance',
    );
    expect(m.raiz().querySelector('[data-sin-historial]')).toBeNull();
  });

  it('sin eventos lo dice; foco al panel al abrir y de vuelta a la fila al cerrar', async () => {
    const m = await montar();
    expect(document.activeElement?.hasAttribute('data-titulo')).toBe(true);
    m.pedir('pc-1').flush({ elementos: [], siguiente: null });
    await m.listo();
    expect(m.raiz().querySelector('[data-sin-historial]')).not.toBeNull();
    m.raiz().querySelector<HTMLButtonElement>('[data-cerrar-historial]')!.click();
    await m.listo();
    expect(m.raiz().querySelector('[data-historial]')).toBeNull();
    expect(document.activeElement?.id).toBe('fila');
  });
});

// IT-769 (SPEC-SYN-003 §6; lista cerrada de órdenes SPEC-SYN-002 §10): textos de tipos y estados del servidor.
// Bloque aparte: son funciones puras, sin TestBed ni el verify() del bloque de pantalla.
describe('Portal: textos de orden del historial de PC (IT-769)', () => {
  it('IT-769 prueba 1: orden renombrarPc rechazada dice «Renombrar PC» y «rechazada»', () => {
    const texto = textoDeEvento({
      ...ev('o1'),
      clase: 'orden',
      resultado: 'rechazada',
      tipoDeOrden: 'renombrarPc',
      usuarioId: null,
    } as EventoDeHistorial);
    expect(texto).toBe('Orden Renombrar PC: rechazada');
  });

  it('IT-769 prueba 2: altaPc ejecutada y reasignarPc cancelada muestran sus textos', () => {
    const alta = textoDeEvento({
      ...ev('o2'),
      clase: 'orden',
      resultado: 'ejecutada',
      tipoDeOrden: 'altaPc',
      usuarioId: null,
    } as EventoDeHistorial);
    const reasignar = textoDeEvento({
      ...ev('o3'),
      clase: 'orden',
      resultado: 'cancelada',
      tipoDeOrden: 'reasignarPc',
      usuarioId: null,
    } as EventoDeHistorial);
    expect(alta).toBe('Orden Alta de PC: ejecutada');
    expect(reasignar).toBe('Orden Reasignar PC: cancelada');
  });

  it('IT-769 prueba 3: estado fallida (ya no existe) y tipo desconocido se muestran tal cual', () => {
    const fallida = textoDeEvento({
      ...ev('o4'),
      clase: 'orden',
      resultado: 'fallida',
      tipoDeOrden: 'suspenderPc',
      usuarioId: null,
    } as EventoDeHistorial);
    const desconocido = textoDeEvento({
      ...ev('o5'),
      clase: 'orden',
      resultado: 'pendiente',
      tipoDeOrden: 'tipoNuevo',
      usuarioId: null,
    } as EventoDeHistorial);
    expect(fallida).toBe('Orden Suspender PC: fallida');
    expect(desconocido).toBe('Orden tipoNuevo: pendiente');
  });
});
