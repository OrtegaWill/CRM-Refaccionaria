import { HttpClient } from '@angular/common/http';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { MENSAJE_SOLICITUD_PENDIENTE, PRESENTADOR_DE_AUTORIZACION } from '@nucleo';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, boton, capa, configurar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { crearPresentador } from './presentador';

const RUTA = `${API}/pos/turnos/t-1/corte`;
const R428 = { status: 428, statusText: 'Precondition Required' };
/** Copiado del 428 que arma `ManejoErroresMiddleware` cuando la solicitud es reservada (DEC-153): sin valor, límite, unidad ni detalles. */
const RESERVADA = {
  tipo: 'requiere-autorizacion',
  solicitudId: 'sol-9',
  accion: 'pos.corte.autorizar_diferencia',
  motivoRequerido: true,
  reservada: true,
  descripcion: 'Hay una diferencia que otra persona debe autorizar',
};
const esperar = async (ms = 20) => new Promise<void>((r) => setTimeout(r, ms));

async function montar(avisos: string[] = []) {
  const ctl = configurar([], { banderas: { core002: true } }, [
    {
      provide: PRESENTADOR_DE_AUTORIZACION,
      useFactory: () => crearPresentador(TestBed.inject(Injector)),
    },
  ]);
  await conSesion(ctl);
  vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar').mockImplementation((m: string) => {
    avisos.push(m);
    return 0;
  });
  const resultado = firstValueFrom(
    TestBed.inject(HttpClient).post(RUTA, {}, { headers: { 'Idempotency-Key': 'K-1' } }),
  ).then(
    (v) => ({ ok: true as const, v }),
    (e) => ({ ok: false as const, e }),
  );
  ctl.expectOne(RUTA).flush(RESERVADA, R428);
  for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++) await esperar(5);
  await esperar(30);
  return { ctl, d: document.querySelector('.ui-dialogo') as HTMLElement, resultado };
}

describe('Diferencia reservada: solo dice que otra persona debe autorizar (IT-049, DEC-153, criterio 3)', () => {
  afterEach(limpiar);

  it('DEC-153: el diálogo no muestra importe, límite, forma, acción ni campos para autorizar aquí', async () => {
    const { d } = await montar();
    expect(d.querySelector('[data-reservada]')).not.toBeNull();
    expect(d.textContent).toContain('Otra persona debe autorizar');
    expect(d.querySelector('[data-valor]')).toBeNull();
    expect(d.querySelector('[data-limite]')).toBeNull();
    expect(d.querySelector('[data-accion]')).toBeNull();
    expect(d.querySelector('input')).toBeNull();
    expect(d.textContent).not.toMatch(/\d/);
    expect(d.textContent).not.toMatch(/\$|límite|diferencia|sobrante|faltante|efectivo|tarjeta/i);
    expect(await violacionesAxe(d)).toEqual([]);
  });

  it('esperar a otra persona deja la solicitud pendiente y devuelve el 428 original, sin valores', async () => {
    const avisos: string[] = [];
    const { d, resultado } = await montar(avisos);
    boton(d, 'Esperar a otra persona')?.click();
    await esperar(30);
    expect(avisos).toEqual([MENSAJE_SOLICITUD_PENDIENTE]);
    const r = await resultado;
    expect(r.ok).toBe(false);
    expect(avisos.join(' ')).not.toMatch(/\d|\$/);
  });

  it('al reintentar, el 428 reservado vuelve a decir lo mismo y nada más', async () => {
    const { d, ctl } = await montar();
    boton(d, 'Cancelar')?.click();
    await esperar(30);
    TestBed.inject(HttpClient)
      .post(RUTA, {}, { headers: { 'Idempotency-Key': 'K-1' } })
      .subscribe({ error: () => undefined });
    ctl.expectOne(RUTA).flush(RESERVADA, R428);
    for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++) await esperar(5);
    await esperar(30);
    const otro = capa();
    expect(otro.textContent).toContain('Otra persona debe autorizar');
    expect(otro.textContent).not.toMatch(/\d|\$/);
  });
});

describe('Solicitud reservada en las listas de quien la pidió (IT-049, DEC-153)', () => {
  it('un valor nulo no se muestra ni se deduce', async () => {
    const { textoDeValorConUnidad } = await import('../administracion/compartido/etiquetas');
    expect(textoDeValorConUnidad(null, 'importe')).toBe('Lo ve quien autoriza');
    expect(textoDeValorConUnidad(null, 'importe')).not.toMatch(/\d|\$/);
  });
});
