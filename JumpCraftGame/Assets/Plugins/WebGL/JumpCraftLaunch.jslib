mergeInto(LibraryManager.library, {
    JumpCraftSetLaunchReceiverAvailable: function (available) {
        if (window.jumpCraftWebGLBridge) {
            window.jumpCraftWebGLBridge.setReceiverAvailable(available !== 0);
        }
    },

    JumpCraftCompleteLocalMultiplayerLaunch: function (errorCodePtr) {
        if (window.jumpCraftWebGLBridge) {
            window.jumpCraftWebGLBridge.completeLaunch(errorCodePtr ? UTF8ToString(errorCodePtr) : null);
        }
    }
});
