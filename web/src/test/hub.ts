/** Every connection created in the test. */
export const hubs: FakeHub[] = [];

/** Stands for the SignalR connection. Each test says when an attempt works, fails or ends. */
export class FakeHub {
  serverTimeoutInMilliseconds = 0;
  starts = 0;
  stops = 0;
  connected = false;
  private attempt: PromiseWithResolvers<void> | undefined;
  private readonly handlers = new Map<string, (message: unknown) => void>();
  private onClosed = () => {};

  constructor(readonly settings: object) {
    hubs.push(this);
  }

  on(name: string, handler: (message: unknown) => void) {
    this.handlers.set(name, handler);
  }

  onclose(handler: () => void) {
    this.onClosed = handler;
  }

  start() {
    this.starts++;
    this.attempt = Promise.withResolvers();

    return this.attempt.promise;
  }

  /** Like the real one, it also makes an attempt in progress fail. */
  stop() {
    this.stops++;
    this.refuse();
    if (this.connected) {
      this.drop();
    }

    return Promise.resolve();
  }

  accept() {
    this.connected = true;
    this.attempt?.resolve();
  }

  refuse() {
    this.attempt?.reject(new Error('The connection failed.'));
  }

  drop() {
    this.connected = false;
    this.onClosed();
  }

  receive(message: unknown, name = 'OrderStatusChanged') {
    this.handlers.get(name)?.(message);
  }
}

/** Takes the place of HubConnectionBuilder in vi.mock. */
export class FakeHubBuilder {
  private settings = {};

  withUrl(url: string, options: unknown) {
    this.settings = { ...this.settings, url, options };

    return this;
  }

  configureLogging(logLevel: unknown) {
    this.settings = { ...this.settings, logLevel };

    return this;
  }

  build() {
    return new FakeHub(this.settings);
  }
}
