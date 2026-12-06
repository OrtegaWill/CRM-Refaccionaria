import { Component, inject } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { violacionesAxe } from '../pruebas/axe';
import { operacionEnDialogo } from './operacion-en-dialogo';
import { SuperposicionServicio } from './superposicion.servicio';
import { RefSuperposicion } from './superposicion.tipos';

/** Lo que cada prueba controla desde fuera: la respuesta del servidor llega cuando la prueba quiere. */
const escenario = {
  envios: 0,
  responder: (valor: string): void => void valor,
  fallar: (): void => undefined,
  sinRespuesta: false,
  captura: false,
  preguntasDeDescarte: 0,
  tardias: [] as string[],
};

@Component({
  template: `
    <p>¿Cerrar sin confirmar?</p>
    <button id="no" (click)="ref.cerrar(false)">Seguir esperando</button>
    <button id="si" (click)="ref.cerrar(true)">Cerrar sin confirmar</button>
  `,
})
class Pregunta {
  readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
}

@Component({
  template: `
    <label for="dato">Dato</label>
    <input id="dato" />
    <button id="enviar" (click)="enviar()">Enviar</button>
    <button id="cancelar" (click)="ref.intentarCerrar()">Cancelar</button>
  `,
})
class Captura {
  readonly ref = inject<RefSuperposicion<string>>(RefSuperposicion);
  private readonly superposicion = inject(SuperposicionServicio);
  readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: async () => {
      const p = this.superposicion.abrirDialogo<boolean>(Pregunta, {
        titulo: 'Envío sin respuesta',
        rol: 'alertdialog',
      });
      return (await firstValueFrom(p.cerrado)) === true;
    },
    sinRespuesta: () => escenario.sinRespuesta,
    alDescartar: () => {
      if (escenario.captura) escenario.preguntasDeDescarte++;
      return !escenario.captura;
    },
  });

  async enviar(): Promise<void> {
    const r = await this.operacion.enviar(() => {
      escenario.envios++;
      return new Promise<string>((si, no) => {
        escenario.responder = si;
        escenario.fallar = () => no(new Error('falla ficticia'));
      });
    });
    if (r === null) return;
    if (this.operacion.soltada()) escenario.tardias.push(r);
    else if (!this.ref.cerrada) this.ref.cerrar(r);
  }
}

@Component({ template: `<button id="abre">Abrir</button>` })
class Pantalla {}

/** jsdom no calcula geometría: el CDK ignora como "no visibles" los controles sin ella. */
function simularGeometria() {
  const original = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetWidth');
  Object.defineProperty(HTMLElement.prototype, 'offsetWidth', {
    configurable: true,
    get: () => 1,
  });
  return () => {
    if (original) Object.defineProperty(HTMLElement.prototype, 'offsetWidth', original);
    else delete (HTMLElement.prototype as unknown as Record<string, unknown>)['offsetWidth'];
  };
}

describe('Diálogo con la operación en vuelo (IT-365, P-18; plan de terminación §6.2)', () => {
  let restaurar: () => void;
  let f: ComponentFixture<Pantalla>;
  let servicio: SuperposicionServicio;
  let releidas: number;
  let resultado: unknown;

  const estable = async () => {
    for (let i = 0; i < 3; i++) {
      f.detectChanges();
      await f.whenStable();
    }
  };
  const el = <T extends HTMLElement = HTMLButtonElement>(sel: string) =>
    document.querySelector(sel) as T;
  const pregunta = () => el('[role="alertdialog"]');
  const captura = () => el('[role="dialog"]');
  const enfocado = () => (document.activeElement as HTMLElement).id;
  const escape = async () => {
    (document.activeElement ?? document.body).dispatchEvent(
      new KeyboardEvent('keydown', {
        key: 'Escape',
        keyCode: 27,
        bubbles: true,
        cancelable: true,
      }),
    );
    await estable();
  };
  const pulsar = async (sel: string) => {
    el(sel).focus();
    el(sel).click();
    await estable();
  };
  const abrir = async () => {
    el('#abre').focus();
    const ref = servicio.abrirPanel<string>(Captura, {
      titulo: 'Captura',
      releer: () => releidas++,
    });
    ref.cerrado.subscribe((r) => (resultado = r));
    await estable();
    return ref;
  };

  beforeEach(() => {
    restaurar = simularGeometria();
    Object.assign(escenario, {
      envios: 0,
      sinRespuesta: false,
      captura: false,
      preguntasDeDescarte: 0,
      tardias: [],
    });
    releidas = 0;
    resultado = 'sin cerrar';
    f = TestBed.createComponent(Pantalla);
    f.detectChanges();
    servicio = TestBed.inject(SuperposicionServicio);
  });

  afterEach(() => {
    servicio.cerrarTodo();
    restaurar();
  });

  describe('la lista se relee al cerrar', () => {
    for (const [como, cerrar] of [
      ['Esc', () => escape()],
      ['la X', () => pulsar('[aria-label="Cerrar"]')],
      ['el fondo', () => pulsar('.ui-fondo')],
      ['«Cancelar»', () => pulsar('#cancelar')],
    ] as const) {
      it(`con ${como}, sin resultado, se relee una vez`, async () => {
        await abrir();
        await cerrar();
        expect(captura()).toBeNull();
        expect(releidas).toBe(1);
      });
    }

    it('con respuesta a tiempo cierra con el resultado y relee una sola vez', async () => {
      await abrir();
      await pulsar('#enviar');
      escenario.responder('guardado');
      await estable();
      expect(resultado).toBe('guardado');
      expect(releidas).toBe(1);
      expect(escenario.tardias).toEqual([]);
    });

    it('si no deja cerrar, no relee', async () => {
      escenario.captura = true;
      await abrir();
      await escape();
      expect(captura()).not.toBeNull();
      expect(escenario.preguntasDeDescarte).toBe(1);
      expect(releidas).toBe(0);
    });

    it('cerrarTodo (fin de sesión) no relee, ni al cerrar ni con la respuesta tardía', async () => {
      await abrir();
      await pulsar('#enviar');
      servicio.cerrarTodo();
      await estable();
      escenario.responder('guardado');
      await estable();
      expect(releidas).toBe(0);
      expect(escenario.tardias).toEqual([]);
    });

    it('lo que se abre después de un cerrarTodo vuelve a releer', async () => {
      servicio.cerrarTodo();
      await abrir();
      await escape();
      expect(releidas).toBe(1);
    });

    it('con el servicio bloqueado no se abre nada ni se relee', async () => {
      servicio.bloquear(true);
      await abrir();
      expect(releidas).toBe(0);
      servicio.bloquear(false);
    });
  });

  describe('cierre con la escritura en vuelo o sin respuesta', () => {
    it('Esc pregunta; Esc en la pregunta deja el diálogo abierto y devuelve el foco', async () => {
      await abrir();
      await pulsar('#enviar');
      await escape();
      expect(pregunta()).not.toBeNull();
      expect(captura()).not.toBeNull();
      expect(enfocado()).toBe('no');
      expect(await violacionesAxe(el('.cdk-overlay-container'))).toEqual([]);
      await escape();
      expect(pregunta()).toBeNull();
      expect(captura()).not.toBeNull();
      expect(enfocado()).toBe('enviar');
      expect(releidas).toBe(0);
    });

    it('al confirmar cierra, devuelve el foco, relee y vuelve a releer con la respuesta tardía', async () => {
      await abrir();
      await pulsar('#enviar');
      await escape();
      await pulsar('#si');
      expect(captura()).toBeNull();
      expect(resultado).toBeUndefined();
      expect(enfocado()).toBe('abre');
      expect(releidas).toBe(1);
      escenario.responder('guardado');
      await estable();
      expect(releidas).toBe(2);
      expect(escenario.tardias).toEqual(['guardado']);
    });

    for (const [como, terminar] of [
      ['responde', () => escenario.responder('guardado')],
      ['falla', () => escenario.fallar()],
    ] as const) {
      it(`si la sesión termina después de confirmar el cierre, ya no está soltada cuando ${como}`, async () => {
        const ref = await abrir();
        const envio = operacionEnDialogo(ref, { confirmarCierre: () => true });
        const r = envio.enviar(
          () =>
            new Promise<string>((si, no) => {
              escenario.responder = si;
              escenario.fallar = () => no(new Error('falla ficticia'));
            }),
        );
        await ref.intentarCerrar();
        await estable();
        expect(envio.soltada()).toBe(true);
        servicio.cerrarTodo();
        terminar();
        await r.catch(() => undefined);
        expect(envio.soltada()).toBe(false);
        expect(releidas).toBe(1);
      });
    }

    it('si la escritura soltada falla, también se vuelve a releer', async () => {
      const ref = await abrir();
      const envio = operacionEnDialogo(ref, { confirmarCierre: () => true });
      let fallar!: () => void;
      const r = envio.enviar(
        () => new Promise<string>((_, no) => (fallar = () => no(new Error('falla ficticia')))),
      );
      await ref.intentarCerrar();
      await estable();
      expect(releidas).toBe(1);
      fallar();
      await expect(r).rejects.toThrow('falla ficticia');
      expect(releidas).toBe(2);
      expect(envio.enVuelo()).toBe(false);
    });

    it('sin respuesta (por confirmar) también pregunta, y al confirmar relee', async () => {
      escenario.sinRespuesta = true;
      await abrir();
      await pulsar('#cancelar');
      expect(pregunta()).not.toBeNull();
      await pulsar('#si');
      expect(captura()).toBeNull();
      expect(releidas).toBe(1);
    });

    it('dos intentos de cierre abren una sola pregunta', async () => {
      const ref = await abrir();
      await pulsar('#enviar');
      void ref.intentarCerrar();
      void ref.intentarCerrar();
      await estable();
      expect(document.querySelectorAll('[role="alertdialog"]')).toHaveLength(1);
      await pulsar('#no');
      await escape();
      expect(pregunta()).not.toBeNull();
    });

    it('si la respuesta llega mientras se pregunta, manda la respuesta', async () => {
      await abrir();
      await pulsar('#enviar');
      await escape();
      escenario.responder('guardado');
      await estable();
      expect(resultado).toBe('guardado');
      await pulsar('#si');
      expect(escenario.tardias).toEqual([]);
      expect(releidas).toBe(1);
    });

    it('un segundo envío con uno en vuelo no sale', async () => {
      await abrir();
      await pulsar('#enviar');
      await pulsar('#enviar');
      expect(escenario.envios).toBe(1);
      escenario.responder('guardado');
      await estable();
      expect(resultado).toBe('guardado');
    });
  });
});
