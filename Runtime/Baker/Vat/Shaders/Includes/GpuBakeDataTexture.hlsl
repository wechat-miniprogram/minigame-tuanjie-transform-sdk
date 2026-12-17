#ifndef WXGAME_GPU_BAKE_DATA_TEXTURE_INCLUDED
#define WXGAME_GPU_BAKE_DATA_TEXTURE_INCLUDED

// Schema-neutral addressing for data textures packed into equally sized
// Texture2DArray pages.
int3 WXGBLinearIndexToPageCoord(
    uint linearIndex,
    uint pageWidth,
    uint pagePixelCount)
{
    uint pageIndex = linearIndex / pagePixelCount;
    uint pagePixelIndex =
        linearIndex - pageIndex * pagePixelCount;
    return int3(
        (int)(pagePixelIndex % pageWidth),
        (int)(pagePixelIndex / pageWidth),
        (int)pageIndex);
}

int3 WXGBAdvanceDataTextureCoord(
    int3 coord,
    int pageWidth,
    int pageHeight)
{
    coord.x += 1;
    if (coord.x >= pageWidth)
    {
        coord.x = 0;
        coord.y += 1;
        if (coord.y >= pageHeight)
        {
            coord.y = 0;
            coord.z += 1;
        }
    }
    return coord;
}

int3 WXGBGetDataTextureCoord(
    int frameIndex,
    int elementIndex,
    int fieldIndex,
    int texelsPerElement,
    int totalFrameCount,
    int pageWidth,
    int pageHeight)
{
    // Indices and page sizes are non-negative. Unsigned division and
    // modulus avoid the slower signed-integer paths.
    uint linearIndex =
        ((uint)elementIndex * (uint)totalFrameCount + (uint)frameIndex) *
        (uint)texelsPerElement +
        (uint)fieldIndex;
    uint uPageWidth = (uint)pageWidth;
    uint pagePixelCount = uPageWidth * (uint)pageHeight;
    return WXGBLinearIndexToPageCoord(
        linearIndex,
        uPageWidth,
        pagePixelCount);
}


#endif
