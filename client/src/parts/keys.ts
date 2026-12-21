/** Which way each arrow key points on the screen. */
export const ARROWS: Record<string, [number, number] | undefined> = {
  ArrowUp: [0, -1], ArrowDown: [0, 1], ArrowLeft: [-1, 0], ArrowRight: [1, 0],
};
