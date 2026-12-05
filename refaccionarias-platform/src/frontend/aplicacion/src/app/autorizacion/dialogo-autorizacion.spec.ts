import { HttpClient } from '@angular/common/http';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { MENSAJE_SOLICITUD_PENDIENTE, PRESENTADOR_DE_AUTORIZACION, SesionServicio } from '@nucleo';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  boton,
  campoPorEtiqueta,
  capa,
  configurar,
  conSesion,
  contieneTexto,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { crearPresentador } from './presentador';

const RUTA = `${API}/ventas/descuentos`;
const APROBAR = `${API}/core/autorizaciones/sol-1/aprobar`;
const SOLICITUD = {
  tipo: 'requiere-autorizacion',
  solicitudId: 'sol-1',
  accion: 'ven.descuento.autorizar',
  motivoRequerido: false,
  valorSolicitado: 10,
  limiteUsuario: 5,
};
const R428 = { status: 428, statusText: 'Precondition Required' };
const SECRETO = 'contrasena-del-jefe-777';
const RESUELTA = { id: 'sol-1', estado: 'aprobada' };

async function montar(solicitud = SOLICITUD, avisos: string[] = []) {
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
  const http = TestBed.inject(HttpClient);
  const resultado = firstValueFrom(
    http.post(RUTA, { lineaId: 'l1' }, { headers: { 'Idempotency-Key': 'K-1' } }),
  ).then(
    (v) => ({ ok: true as const, v }),
    (e) => ({ ok: false as const, e }),
  );
  ctl.expectOne(RUTA).flush(solicitud, R428);
  // El diálogo se carga de forma diferida: se espera a que aparezca.
  for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++)
    await new Promise<void>((r) => setTimeout(r, 5));
  await esperar(30);
  const d = document.querySelector('.ui-dialogo') as HTMLElement;
  return { ctl, d, resultado };
}

async function capturar(d: HTMLElement, acceso = 'jefe', contrasena = SECRETO, motivo?: string) {
  escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), acceso);
  escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), contrasena);
  if (motivo !== undefined) escribir(campoPorEtiqueta(d, 'Motivo'), motivo);
}

const esperar = async (ms = 20) => new Promise<void>((r) => setTimeout(r, ms));

describe('Diálogo de autorización (IT-020, alcance 1; SPEC-CORE-002 §6.1)', () => {
  afterEach(limpiar);

  it('muestra la acción, el valor solicitado y el límite del usuario; axe sin violaciones', async () => {
    const { d, ctl } = await montar();
    expect(d.querySelector('[data-accion]')?.textContent).toContain('Descuento mayor al permitido');
    expect(d.querySelector('[data-accion]')?.textContent).not.toContain('autorizar');
    expect(d.querySelector('[data-valor]')?.textContent).toContain('10');
    expect(d.querySelector('[data-limite]')?.textContent).toContain('5');
    expect(await violacionesAxe(capa())).toEqual([]);
    expect(ctl).toBeTruthy();
  });

  it('IT-052: con el diálogo más alto que la ventana, los botones quedan pegados abajo (el cuerpo se desplaza)', async () => {
    const { d } = await montar();
    const acciones = d.querySelector('.acciones') as HTMLElement;
    expect(getComputedStyle(acciones).position).toBe('sticky');
    expect(boton(d, 'Autorizar')).toBeTruthy();
    expect(acciones.contains(boton(d, 'Autorizar') as HTMLElement)).toBe(true);
    expect(
      getComputedStyle(d.querySelector('.ui-superposicion__cuerpo') as HTMLElement).overflow,
    ).toContain('auto');
  });

  it('H1: dice en una frase qué se autoriza y lista sus detalles', async () => {
    const { d } = await montar({
      ...SOLICITUD,
      descripcion: 'Vender bajo el costo: Balata delantera Ficticia',
      detalles: [
        { etiqueta: 'Producto', valor: 'Balata delantera Ficticia' },
        { etiqueta: 'Precio pedido', valor: '$90.00' },
      ],
    } as typeof SOLICITUD);
    expect(d.querySelector('[data-accion]')?.textContent).toContain(
      'Vender bajo el costo: Balata delantera Ficticia',
    );
    const detalles = [...d.querySelectorAll('[data-detalles]')].map((e) => e.textContent).join(' ');
    expect(detalles).toContain('Producto');
    expect(detalles).toContain('Balata delantera Ficticia');
    expect(detalles).toContain('Precio pedido');
    expect(detalles).toContain('$90.00');
    expect(d.textContent).not.toContain('ven.descuento.autorizar');
  });

  it.each([
    { unidad: 'porcentaje', valor: '10 %', limite: '5 %' },
    { unidad: 'importe', valor: '$10.00', limite: '$5.00' },
    { unidad: 'cantidad', valor: '10 unidades', limite: '5 unidades' },
  ])('precisión 4: el valor y el límite llevan su unidad ($unidad)', async (c) => {
    const { d } = await montar({ ...SOLICITUD, unidad: c.unidad } as typeof SOLICITUD);
    expect(d.querySelector('[data-valor]')?.textContent?.trim()).toBe(c.valor);
    expect(d.querySelector('[data-limite]')?.textContent?.trim()).toBe(c.limite);
  });

  it('criterio 2: autoriza aquí con credenciales, reenvía con autorizacionId y la misma clave', async () => {
    const { d, ctl, resultado } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    const q = ctl.expectOne(APROBAR);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ credenciales: { nombreAcceso: 'jefe', contrasena: SECRETO } });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(RESUELTA);
    await esperar();
    const reenvio = ctl.expectOne(RUTA);
    expect(reenvio.request.body).toEqual({ lineaId: 'l1', autorizacionId: 'sol-1' });
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe('K-1');
    reenvio.flush({ folio: 'V-1' });
    expect(await resultado).toEqual({ ok: true, v: { folio: 'V-1' } });
  });

  it('criterio 3: tras cerrar, la contraseña no queda en el DOM, el estado ni el almacenamiento', async () => {
    const { d, ctl, resultado } = await montar();
    await capturar(d);
    expect(document.body.innerHTML).not.toContain(SECRETO); // el valor del campo no es atributo
    boton(d, 'Autorizar')?.click();
    await esperar();
    ctl.expectOne(APROBAR).flush(RESUELTA);
    await esperar();
    ctl.expectOne(RUTA).flush({});
    await resultado;
    await esperar();
    expect(document.querySelector('.ui-dialogo')).toBeNull();
    expect(document.querySelector('input[type="password"]')).toBeNull();
    expect(document.body.textContent).not.toContain(SECRETO);
    expect(JSON.stringify({ ...localStorage })).not.toContain(SECRETO);
    expect(JSON.stringify({ ...sessionStorage })).not.toContain(SECRETO);
    expect(contieneTexto(TestBed.inject(SesionServicio), SECRETO)).toBe(false);
  });

  it('criterio 3: ante un error la contraseña se borra del campo y de la pantalla', async () => {
    const { d, ctl } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    ctl
      .expectOne(APROBAR)
      .flush(
        { tipo: 'autenticacion', codigo: 'core.sesion.credenciales_o_acceso_no_validos' },
        { status: 401, statusText: 'x' },
      );
    await esperar();
    expect(campoPorEtiqueta(d, 'Contraseña del autorizador')?.value).toBe('');
    expect(d.textContent).toContain('Credenciales o acceso no válidos.');
    expect(d.textContent).not.toContain(SECRETO);
  });

  it('401 uniforme: no cierra ni renueva la sesión del solicitante (DEC-085)', async () => {
    const { d, ctl } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    ctl
      .expectOne(APROBAR)
      .flush(
        { tipo: 'autenticacion', codigo: 'core.sesion.credenciales_o_acceso_no_validos' },
        { status: 401, statusText: 'x' },
      );
    await esperar();
    ctl.expectNone(`${API}/core/sesiones/renovar`);
    expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
    expect(document.querySelector('.ui-dialogo')).not.toBeNull();
    ctl.expectNone(RUTA);
  });

  it('422 limite_insuficiente y autoautorizacion_no_permitida: mensaje claro y el diálogo sigue abierto', async () => {
    const { d, ctl } = await montar();
    for (const [codigo, texto] of [
      ['core.autorizacion.limite_insuficiente', 'límite de esa persona no alcanza'],
      [
        'core.autorizacion.autoautorizacion_no_permitida',
        'No puedes autorizar tu propia solicitud',
      ],
    ]) {
      await capturar(d);
      boton(d, 'Autorizar')?.click();
      await esperar();
      ctl.expectOne(APROBAR).flush({ codigo }, { status: 422, statusText: 'x' });
      await esperar();
      expect(d.querySelector('[data-error]')?.textContent).toContain(texto);
      expect(boton(d, 'Autorizar')).not.toBeNull();
    }
  });

  it('409 transicion_invalida: dice que ya se resolvió y ya no ofrece autorizar', async () => {
    const { d, ctl } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    ctl
      .expectOne(APROBAR)
      .flush({ codigo: 'core.autorizacion.transicion_invalida' }, { status: 409, statusText: 'x' });
    await esperar();
    expect(d.querySelector('[data-error]')?.textContent).toContain('ya fue resuelta');
    expect(boton(d, 'Autorizar')).toBeNull();
  });

  it('403 sin permiso: se avisa y el diálogo sigue abierto', async () => {
    const { d, ctl } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    ctl
      .expectOne(APROBAR)
      .flush({ codigo: 'core.permiso.denegado' }, { status: 403, statusText: 'x' });
    await esperar();
    expect(d.querySelector('[data-error]')?.textContent).toContain('No tienes permiso');
  });

  it('exige acceso y contraseña, y el motivo cuando es obligatorio; no llama al servidor', async () => {
    const { d, ctl } = await montar({ ...SOLICITUD, motivoRequerido: true });
    boton(d, 'Autorizar')?.click();
    await esperar();
    ctl.expectNone(APROBAR);
    expect(d.textContent).toContain('Escribe el acceso del autorizador.');
    expect(d.textContent).toContain('Escribe la contraseña del autorizador.');
    expect(d.textContent).toContain('Escribe el motivo de la autorización.');
    await capturar(d, 'jefe', SECRETO, 'Cliente frecuente');
    boton(d, 'Autorizar')?.click();
    await esperar();
    const q = ctl.expectOne(APROBAR);
    expect((q.request.body as { motivo: string }).motivo).toBe('Cliente frecuente');
    q.flush(RESUELTA);
  });

  it('opción B: «Esperar a otra persona» deja la solicitud pendiente y no reenvía', async () => {
    const avisos: string[] = [];
    const { d, ctl, resultado } = await montar(SOLICITUD, avisos);
    boton(d, 'Esperar a otra persona')?.click();
    const r = await resultado;
    expect(r.ok).toBe(false);
    ctl.expectNone(APROBAR);
    ctl.expectNone(RUTA);
    // La decisión es `pendiente` (no `cancelada`): la persona recibe el aviso de que quedó pendiente.
    expect(avisos).toEqual([MENSAJE_SOLICITUD_PENDIENTE]);
    expect(MENSAJE_SOLICITUD_PENDIENTE).toContain('vuelve a guardar con los mismos datos');
  });

  it('IT-029: «cat.precio.autorizar» se dice como «Precio bajo el costo»; una acción sin texto muestra su código', async () => {
    const a = await montar({ ...SOLICITUD, accion: 'cat.precio.autorizar' });
    expect(a.d.querySelector('[data-accion]')?.textContent?.trim()).toBe('Precio bajo el costo');
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar({ ...SOLICITUD, accion: 'otra.cosa.autorizar' });
    expect(b.d.querySelector('[data-accion]')?.textContent?.trim()).toBe(
      'Otra acción que necesita autorización',
    );
    expect(b.d.querySelector('[data-accion]')?.textContent).not.toContain('otra.cosa');
  });

  it('IT-029 C2: el diálogo dice qué hacer al esperar a otra persona', async () => {
    const { d } = await montar(SOLICITUD);
    expect(d.querySelector('[data-ayuda-espera]')?.textContent).toContain(
      'vuelve a guardar con los mismos datos y la operación termina',
    );
  });

  it('con la aprobación en vuelo, Cancelar está deshabilitado y Esc no cierra el diálogo', async () => {
    const { d, ctl, resultado } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    expect((d.querySelector('[data-cancelar]') as HTMLButtonElement).disabled).toBe(true);
    d.querySelector('[data-cancelar]')?.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }),
    );
    await esperar();
    expect(document.querySelector('.ui-dialogo')).not.toBeNull();
    ctl.expectOne(APROBAR).flush(RESUELTA);
    await esperar();
    ctl.expectOne(RUTA).flush({ listo: true });
    expect((await resultado).ok).toBe(true);
  });

  it('IT-328 T4, diseño §4 y §5: con la aprobación en vuelo, ni la X ni Esc fuera del contenido cierran', async () => {
    const { d, ctl, resultado } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    const x = d.querySelector('button[aria-label="Cerrar"]') as HTMLButtonElement;
    x.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    x.click();
    await esperar();
    expect(document.querySelector('.ui-dialogo')).not.toBeNull();
    ctl.expectOne(APROBAR).flush(RESUELTA);
    await esperar();
    ctl.expectOne(RUTA).flush({ listo: true });
    expect((await resultado).ok).toBe(true);
  });

  it('Cancelar y Esc cierran sin reenviar y sin credenciales a la vista', async () => {
    const { d, ctl, resultado } = await montar();
    await capturar(d);
    d.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    const r = await resultado;
    expect(r.ok).toBe(false);
    expect(document.body.textContent).not.toContain(SECRETO);
    ctl.expectNone(RUTA);
  });

  it('422 no_valida tras autorizar: ofrece volver a pedir con una confirmación', async () => {
    const { d, ctl } = await montar();
    await capturar(d);
    boton(d, 'Autorizar')?.click();
    await esperar();
    ctl.expectOne(APROBAR).flush(RESUELTA);
    await esperar();
    ctl
      .expectOne(RUTA)
      .flush({ codigo: 'core.autorizacion.no_valida' }, { status: 422, statusText: 'x' });
    for (let i = 0; i < 100 && !document.querySelector('[role="alertdialog"]'); i++)
      await esperar(5);
    const a = document.querySelector('[role="alertdialog"]') as HTMLElement;
    expect(a.textContent).toContain('La autorización ya no sirve');
    boton(a, 'Volver a pedir')?.click();
    await esperar();
    expect(ctl.expectOne(RUTA).request.body).toEqual({ lineaId: 'l1' });
  });
});
