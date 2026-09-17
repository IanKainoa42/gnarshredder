// GnarVideoWriter — H.264 .mp4 encoder for the replay exporter, plus a
// Photos save and the share sheet. Frames arrive as top-down BGRA from a
// Metal readback, one at a time, in order.
//
// Status codes mirror NativeVideoWriter.Status in C#:
//   -1 error, 0 idle, 1 writing, 2 finishing, 3 finished, 4 saving, 5 saved

#import <AVFoundation/AVFoundation.h>
#import <Photos/Photos.h>
#import <UIKit/UIKit.h>
#import <CoreVideo/CoreVideo.h>

extern "C" UIViewController* UnityGetGLViewController();

static AVAssetWriter* gWriter = nil;
static AVAssetWriterInput* gInput = nil;
static AVAssetWriterInputPixelBufferAdaptor* gAdaptor = nil;
static int gWidth = 0;
static int gHeight = 0;
static int gFps = 30;
static BOOL gFlip = NO;
static volatile int gStatus = 0;
static char gLastError[512] = {0};

static void SetError(NSString* message)
{
    NSLog(@"[GnarVideo] %@", message);
    const char* utf8 = message.UTF8String ?: "unknown error";
    strncpy(gLastError, utf8, sizeof(gLastError) - 1);
    gLastError[sizeof(gLastError) - 1] = 0;
    gStatus = -1;
}

static void Teardown()
{
    gWriter = nil;
    gInput = nil;
    gAdaptor = nil;
}

extern "C" int GnarVideo_Begin(const char* path, int width, int height, int fps, int flipVertical)
{
    @autoreleasepool
    {
        Teardown();
        gLastError[0] = 0;
        gWidth = width;
        gHeight = height;
        gFps = fps > 0 ? fps : 30;
        gFlip = flipVertical != 0;

        NSString* nsPath = [NSString stringWithUTF8String:path];
        [[NSFileManager defaultManager] removeItemAtPath:nsPath error:nil];
        NSURL* url = [NSURL fileURLWithPath:nsPath];

        NSError* error = nil;
        gWriter = [[AVAssetWriter alloc] initWithURL:url fileType:AVFileTypeMPEG4 error:&error];
        if (gWriter == nil || error != nil)
        {
            SetError([NSString stringWithFormat:@"could not create writer: %@", error.localizedDescription]);
            Teardown();
            return -1;
        }

        NSDictionary* settings = @{
            AVVideoCodecKey: AVVideoCodecTypeH264,
            AVVideoWidthKey: @(width),
            AVVideoHeightKey: @(height),
            AVVideoCompressionPropertiesKey: @{
                AVVideoAverageBitRateKey: @(MAX(4, width * height / 250) * 1000),
                AVVideoExpectedSourceFrameRateKey: @(gFps),
                AVVideoMaxKeyFrameIntervalKey: @(gFps * 2),
                AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel
            }
        };

        gInput = [AVAssetWriterInput assetWriterInputWithMediaType:AVMediaTypeVideo outputSettings:settings];
        gInput.expectsMediaDataInRealTime = NO;

        NSDictionary* poolAttributes = @{
            (NSString*)kCVPixelBufferPixelFormatTypeKey: @(kCVPixelFormatType_32BGRA),
            (NSString*)kCVPixelBufferWidthKey: @(width),
            (NSString*)kCVPixelBufferHeightKey: @(height),
            (NSString*)kCVPixelBufferIOSurfacePropertiesKey: @{}
        };
        gAdaptor = [AVAssetWriterInputPixelBufferAdaptor assetWriterInputPixelBufferAdaptorWithAssetWriterInput:gInput
                                                                                       sourcePixelBufferAttributes:poolAttributes];

        if (![gWriter canAddInput:gInput])
        {
            SetError(@"writer rejected the video input");
            Teardown();
            return -1;
        }

        [gWriter addInput:gInput];
        if (![gWriter startWriting])
        {
            SetError([NSString stringWithFormat:@"startWriting failed: %@", gWriter.error.localizedDescription]);
            Teardown();
            return -1;
        }

        [gWriter startSessionAtSourceTime:kCMTimeZero];
        gStatus = 1;
        return 0;
    }
}

extern "C" int GnarVideo_AppendFrame(const unsigned char* bgra, int width, int height, int frameIndex)
{
    @autoreleasepool
    {
        if (gWriter == nil || gAdaptor == nil || gStatus != 1)
        {
            SetError(@"append without an open writer");
            return -1;
        }

        if (width != gWidth || height != gHeight)
        {
            SetError([NSString stringWithFormat:@"frame size %dx%d does not match %dx%d", width, height, gWidth, gHeight]);
            return -1;
        }

        // Offline encode: the input is normally ready by the time the next
        // readback lands. Wait briefly when it is not rather than drop.
        int waited = 0;
        while (!gInput.readyForMoreMediaData && waited < 2000)
        {
            usleep(1000);
            waited++;
        }

        if (!gInput.readyForMoreMediaData)
        {
            SetError(@"encoder never became ready");
            return -1;
        }

        CVPixelBufferRef pixelBuffer = NULL;
        CVPixelBufferPoolRef pool = gAdaptor.pixelBufferPool;
        CVReturn result = pool != NULL
            ? CVPixelBufferPoolCreatePixelBuffer(kCFAllocatorDefault, pool, &pixelBuffer)
            : CVPixelBufferCreate(kCFAllocatorDefault, width, height, kCVPixelFormatType_32BGRA, NULL, &pixelBuffer);
        if (result != kCVReturnSuccess || pixelBuffer == NULL)
        {
            SetError([NSString stringWithFormat:@"pixel buffer alloc failed (%d)", (int)result]);
            return -1;
        }

        CVPixelBufferLockBaseAddress(pixelBuffer, 0);
        unsigned char* dst = (unsigned char*)CVPixelBufferGetBaseAddress(pixelBuffer);
        size_t dstStride = CVPixelBufferGetBytesPerRow(pixelBuffer);
        size_t srcStride = (size_t)width * 4;
        for (int row = 0; row < height; row++)
        {
            int srcRow = gFlip ? (height - 1 - row) : row;
            memcpy(dst + row * dstStride, bgra + srcRow * srcStride, srcStride);
        }
        CVPixelBufferUnlockBaseAddress(pixelBuffer, 0);

        CMTime time = CMTimeMake(frameIndex, gFps);
        BOOL appended = [gAdaptor appendPixelBuffer:pixelBuffer withPresentationTime:time];
        CVPixelBufferRelease(pixelBuffer);

        if (!appended)
        {
            SetError([NSString stringWithFormat:@"append failed at frame %d: %@", frameIndex, gWriter.error.localizedDescription]);
            return -1;
        }

        return 0;
    }
}

extern "C" void GnarVideo_Finish()
{
    @autoreleasepool
    {
        if (gWriter == nil)
        {
            if (gStatus != -1) gStatus = 3;
            return;
        }

        gStatus = 2;
        [gInput markAsFinished];
        AVAssetWriter* writer = gWriter;
        [writer finishWritingWithCompletionHandler:^{
            if (writer.status == AVAssetWriterStatusCompleted)
            {
                gStatus = 3;
            }
            else
            {
                SetError([NSString stringWithFormat:@"finish failed: %@", writer.error.localizedDescription]);
            }
            Teardown();
        }];
    }
}

extern "C" int GnarVideo_Status()
{
    return gStatus;
}

extern "C" const char* GnarVideo_LastError()
{
    return gLastError;
}

extern "C" void GnarVideo_SaveToPhotos(const char* path)
{
    @autoreleasepool
    {
        NSURL* url = [NSURL fileURLWithPath:[NSString stringWithUTF8String:path]];
        gStatus = 4;
        [PHPhotoLibrary requestAuthorizationForAccessLevel:PHAccessLevelAddOnly handler:^(PHAuthorizationStatus status) {
            if (status != PHAuthorizationStatusAuthorized && status != PHAuthorizationStatusLimited)
            {
                SetError(@"Photos access denied — allow it in Settings to save rides");
                return;
            }

            [[PHPhotoLibrary sharedPhotoLibrary] performChanges:^{
                [PHAssetChangeRequest creationRequestForAssetFromVideoAtFileURL:url];
            } completionHandler:^(BOOL success, NSError* error) {
                if (success)
                {
                    gStatus = 5;
                }
                else
                {
                    SetError([NSString stringWithFormat:@"Photos save failed: %@", error.localizedDescription]);
                }
            }];
        }];
    }
}

extern "C" void GnarVideo_Share(const char* path)
{
    @autoreleasepool
    {
        NSURL* url = [NSURL fileURLWithPath:[NSString stringWithUTF8String:path]];
        dispatch_async(dispatch_get_main_queue(), ^{
            UIViewController* host = UnityGetGLViewController();
            if (host == nil) return;

            UIActivityViewController* sheet = [[UIActivityViewController alloc] initWithActivityItems:@[url]
                                                                                applicationActivities:nil];
            UIPopoverPresentationController* popover = sheet.popoverPresentationController;
            if (popover != nil)
            {
                // iPad and iOS-on-Mac present as a popover; anchor it to the
                // bottom centre where the export bar sits.
                UIView* view = host.view;
                popover.sourceView = view;
                popover.sourceRect = CGRectMake(view.bounds.size.width * 0.5, view.bounds.size.height - 8, 1, 1);
                popover.permittedArrowDirections = UIPopoverArrowDirectionDown;
            }

            [host presentViewController:sheet animated:YES completion:nil];
        });
    }
}
