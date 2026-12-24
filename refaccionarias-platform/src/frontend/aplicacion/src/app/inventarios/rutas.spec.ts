import { Dialog } from '@angular/cdk/dialog';
import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { firstValueFrom } from 'rxjs';
import {
  API,
  asentar,
  boton,
  configurar,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

/** Abre sesión con esos permisos y, si se dan, los módulos que admite el tipo de esta PC (IT-029, C4). */
async function ir(url: string, concedidos: string[], inv: boolean, modulos?: string[]) {
  const ctl = configurar(routes, { banderas: { inv } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({
    permisos: permisos(...concedidos),
    ...(modulos ? { modulosDeLaPc: modulos } : {}),
  });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
  }
  ctl.match(() => true);
  return {
    url: () => TestBed.inject(Router).url,
    el: h.fixture.nativeElement as HTMLElement,
    f: h.fixture,
  };
}

const SOLO_CONSULTA = ['inv.existencia.consultar'];

describe('Rutas de INV detrás de la bandera inv (IT-030)', () => {
  afterEach(limpiar);

  it('con la bandera apagada, /existencias sigue siendo la pantalla pendiente de siempre', async () => {
    const r = await ir('/existencias', SOLO_CONSULTA, false);
    expect(r.url()).toBe('/existencias');
    expect(r.el.querySelector('app-pantalla-pendiente')).not.toBeNull();
    expect(r.el.querySelector('app-seccion-con-subsecciones')).toBeNull();
  });

  it('con la bandera apagada, una subruta como /existencias/almacenes no coincide con ninguna ruta', async () => {
    await expect(ir('/existencias/almacenes', SOLO_CONSULTA, false)).rejects.toThrow(
      /Cannot match any routes/,
    );
  });

  /** Diseño 2026-12: las pestañas que no son principales van en «Más opciones»; se abre para ver todas. */
  const abrirMas = async (r: Awaited<ReturnType<typeof ir>>) => {
    r.el.querySelector<HTMLButtonElement>('[data-mas-opciones]')?.click();
    await asentar(r.f);
  };

  it('encendida, /existencias va a la primera subsección con permiso', async () => {
    const r = await ir('/existencias', SOLO_CONSULTA, true);
    expect(r.url()).toBe('/existencias/saldos');
    // Diseño 2026-12: Reservas no es pestaña principal; está en «Más opciones».
    await abrirMas(r);
    expect(r.el.textContent).toContain('Reservas');
  });

  it('cada subsección solo se ofrece con su permiso', async () => {
    const sin = await ir('/existencias', SOLO_CONSULTA, true);
    await abrirMas(sin);
    for (const t of [
      'Valuación',
      'Existencia inicial',
      'Conteos',
      'Ajustes y mermas',
      'Traspasos',
      'Mínimos y máximos',
    ])
      expect(sin.el.textContent).not.toContain(t);
    TestBed.resetTestingModule();
    const con = await ir(
      '/existencias',
      [
        ...SOLO_CONSULTA,
        'inv.movimiento.registrar',
        'cat.costo.consultar',
        'inv.conteo.ejecutar',
        'inv.ajuste.solicitar',
        'inv.traspaso.recibir',
      ],
      true,
    );
    await abrirMas(con);
    for (const t of [
      'Valuación',
      'Existencia inicial',
      'Conteos',
      'Ajustes y mermas',
      'Traspasos',
      'Mínimos y máximos',
    ])
      expect(con.el.textContent).toContain(t);
  });

  it('criterio 3: por la dirección, /existencias/valuacion y /existencias/apertura sin cat.costo.consultar no se abren', async () => {
    const v = await ir('/existencias/valuacion', SOLO_CONSULTA, true);
    expect(v.url()).not.toBe('/existencias/valuacion');
    TestBed.resetTestingModule();
    const a = await ir(
      '/existencias/apertura',
      [...SOLO_CONSULTA, 'inv.movimiento.registrar'],
      true,
    );
    expect(a.url()).not.toBe('/existencias/apertura');
  });

  it('una subsección sin permiso redirige a la sección en vez de abrirse', async () => {
    const r = await ir('/existencias/conteos', SOLO_CONSULTA, true);
    expect(r.url()).not.toBe('/existencias/conteos');
    TestBed.resetTestingModule();
    const f = await ir('/existencias/conteos/ct-1', SOLO_CONSULTA, true);
    expect(f.url()).not.toBe('/existencias/conteos/ct-1');
  });

  it('criterio 7: una PC cuyo tipo no admite inv no abre /existencias y se le dice por qué', async () => {
    const r = await ir('/existencias', SOLO_CONSULTA, true, ['ven', 'cat']);
    expect(r.url()).toContain('/modulo-no-admitido');
    expect(r.url()).toContain('seccion=existencias');
    TestBed.resetTestingModule();
    const ok = await ir('/existencias', SOLO_CONSULTA, true, ['inv']);
    expect(ok.url()).toBe('/existencias/saldos');
  });

  it('criterio 7: una PC cuyo tipo no admite inv tampoco abre una subsección por la dirección', async () => {
    const r = await ir('/existencias/saldos', SOLO_CONSULTA, true, ['ven']);
    expect(r.url()).toContain('/modulo-no-admitido');
  });

  it('salir de la existencia inicial con líneas capturadas pregunta; sin líneas, no', async () => {
    const r = await ir(
      '/existencias/apertura',
      [...SOLO_CONSULTA, 'inv.movimiento.registrar', 'cat.costo.consultar'],
      true,
    );
    const router = TestBed.inject(Router);
    const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement | null;
    // La pregunta llega después de una cadena asíncrona (guardia con `import()` y diálogo): no se espera un plazo, sino
    // a que se abra o a que la navegación termine sin ella.
    const pregunta = () =>
      firstValueFrom(TestBed.inject(Dialog).afterOpened).then(() => 'preguntó' as const);
    // `whenStable` no sirve aquí: la navegación sigue pendiente mientras la pregunta está abierta.
    const pintar = () => TestBed.inject(ApplicationRef).tick();
    (r.el.querySelector('[data-agregar-linea]') as HTMLButtonElement).click();
    pintar();
    const abierta = pregunta();
    const quedarse = router.navigateByUrl('/existencias/saldos');
    await Promise.race([abierta, quedarse]);
    pintar();
    expect(dialogo()?.textContent).toContain('Hay una captura sin guardar');
    boton(dialogo() as HTMLElement, 'Cancelar')?.click();
    expect(await quedarse).toBe(false);
    expect(r.url()).toBe('/existencias/apertura');
    (r.el.querySelector('[data-quitar-linea]') as HTMLButtonElement).click();
    pintar();
    const otra = pregunta();
    expect(await Promise.race([otra, router.navigateByUrl('/existencias/saldos')])).toBe(true);
  });
});

describe('Ruta de la verificación de saldos (IT-377, CP-INV-89)', () => {
  afterEach(limpiar);

  it('se ofrece y se abre con inv.existencia.consultar', async () => {
    const r = await ir('/existencias/verificacion', SOLO_CONSULTA, true);
    expect(r.url()).toBe('/existencias/verificacion');
    expect(r.el.textContent).toContain('Verificación de saldos');
  });

  it('sin permiso de consulta no se abre', async () => {
    const r = await ir('/existencias/verificacion', ['inv.conteo.ejecutar'], true);
    expect(r.url()).not.toBe('/existencias/verificacion');
  });
});
