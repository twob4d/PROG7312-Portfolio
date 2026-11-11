window.smartXMesh = {
    capture(svg, pointerId) {
        const bounds = svg.getBoundingClientRect();
        svg.setPointerCapture(pointerId);
        return [bounds.width, bounds.height];
    },
    release(svg, pointerId) {
        if (svg.hasPointerCapture(pointerId)) svg.releasePointerCapture(pointerId);
    }
};
